using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task DeleteDayAsync_WhileALookupMapsTheDay_RetiresTheLeaseItStores()
    {
        // Arrange: a lookup maps the day and waits before it stores the lease; the delete renames the file meanwhile, then must wait
        // for the lease, so it doesn't stay to answer from a deleted day.
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        var (active, _) = await MinistryHashesAsync();
        using var mapped = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        store.Days.AfterMapping = () =>
        {
            mapped.Set();
            gate.Wait(Token);
        };
        var find = Task.Run(() => store.FindAsync(MinistryDay, [active[0]], Token), Token);
        try
        {
            // Each wait also ends when the other task ends early, so a broken store fails the test at once instead of waiting.
            SpinWait.SpinUntil(() => mapped.IsSet || find.IsCompleted, TimeSpan.FromSeconds(30));
            mapped.IsSet.ShouldBeTrue();
            store.Days.AfterMapping = null;
            var delete = Task.Run(() => store.DeleteDayAsync(MinistryDay, Token), Token);
            SpinWait.SpinUntil(() => !File.Exists(directory.File("20191121.bin")) || delete.IsCompleted, TimeSpan.FromSeconds(30));
            delete.IsCompleted.ShouldBeFalse();
            gate.Set();
            (await find).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
            (await delete).IsSuccess.ShouldBeTrue();
        }
        finally
        {
            gate.Set();
        }

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        ShouldBeDayNotFound(result, MinistryDay);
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
