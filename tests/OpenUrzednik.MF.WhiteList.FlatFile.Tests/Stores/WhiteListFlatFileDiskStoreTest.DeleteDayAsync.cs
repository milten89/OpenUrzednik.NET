using OpenUrzednik.Core;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task DeleteDayAsync_WhileALookupMapsTheDay_DoesNotWaitAndTheMappingStoresNoLease()
    {
        // Arrange: a lookup maps the day and waits before its check; the delete doesn't wait for it (no lock is held while a day is
        // mapped and checked), and the mapping must then not store its lease, which would answer from a deleted day.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var (active, _) = await MinistryHashesAsync();
        var deleted = RecordDeletes(store);
        var mapped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gate = new ManualResetEventSlim();
        store.Days.AfterMapping = (_, _) =>
        {
            mapped.TrySetResult(true);
            gate.Wait(Token);
            return Task.CompletedTask;
        };
        Task<OpenUrzednikResult<WhiteListFlatFileMatch>> find;
        try
        {
            find = store.FindAsync(MinistryDay, [active[0]], Token);

            // The wait also ends when the lookup ends early, so a broken store fails the test at once instead of waiting.
            await SignalledAsync(mapped.Task, find);
            store.Days.AfterMapping = null;
            (await store.DeleteDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
            find.IsCompleted.ShouldBeFalse();
        }
        finally
        {
            gate.Set();
        }

        // Act: the lookup opens the day again once its mapping ends, and finds it gone.
        var result = await Within(find);

        // Assert
        ShouldBeDayNotFound(result, MinistryDay);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
        deleted.ShouldNotBeEmpty();
        deleted.ShouldAllBe(name => name.StartsWith(".deleted-", StringComparison.Ordinal));
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldBeEmpty();
        ShouldMapNothingIn(directory);
    }

    [Fact]
    public async Task DeleteDayAsync_DayMapped_DeletesItsFile()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Names(directory).ShouldBeEmpty();
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
    }

    [Fact]
    public async Task DeleteDayAsync_DamagedDayKept_ForgetsTheDamage()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var good = await StoredMinistryBytesAsync();
        var (store, _, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        ShouldBeDamaged(await store.FindAsync(MinistryDay, [active[0]], Token));
        var damagedTime = File.GetLastWriteTimeUtc(path);

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert: a good copy that comes back with the damaged file's length and last write time is checked again.
        result.IsSuccess.ShouldBeTrue();
        await File.WriteAllBytesAsync(path, good, Token);
        File.SetLastWriteTimeUtc(path, damagedTime);
        (await store.FindAsync(MinistryDay, [active[0]], Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task DeleteDayAsync_FileMovedAwayWhileMapped_ReturnsDayNotFoundAndUnmapsIt()
    {
        // Arrange: another process took the mapped day's file away.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        var movedAway = Work.File("moved-away.bin");
        File.Move(directory.File("20191121.bin"), movedAway);

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(MinistryDay);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
        MappedFiles.ShouldBeReleased(movedAway);
    }

    [Fact]
    public async Task DeleteDayAsync_DirectoryGone_ReturnsDayNotFound()
    {
        // Arrange: Windows reports a missing directory as a missing file; other systems as a missing directory.
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        store.Days.MoveFile = (_, _, _) => throw new DirectoryNotFoundException("Gone.");

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(MinistryDay);
    }

    [Fact]
    public async Task DeleteDayAsync_RenameFails_ThrowsIOException()
    {
        // Arrange
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        store.Days.MoveFile = (_, _, _) => throw new IOException("In use.");

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => store.DeleteDayAsync(MinistryDay, Token));
        Names(directory).ShouldBe(["20191121.bin"]);
    }

    [Fact]
    public async Task DeleteDayAsync_DeleteRefused_LeavesAHiddenFileForTheNextList()
    {
        // Arrange: the operating system refuses the delete, as when another process holds the day mapped.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        store.Days.DeleteFile = _ => throw new IOException("In use.");

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        Names(directory).ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            name => name.ShouldStartWith(".deleted-"),
            name => name.ShouldEndWith(".bin"));
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldHaveSingleItem();
        store.Days.DeleteFile = File.Delete;
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeleteDayAsync_DeleteRefusedUnauthorized_IsNotAFailure()
    {
        // Arrange
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        store.Days.DeleteFile = _ => throw new UnauthorizedAccessException("Denied.");

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Names(directory).ShouldHaveSingleItem().ShouldStartWith(".deleted-");
    }

    [Fact]
    public async Task DeleteDayAsync_NoDirectory_ReturnsDayNotFound()
    {
        // Arrange
        using var parent = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = parent.File("missing") });

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
    }
}
