using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task GetDayAsync_FileRemovedByAnotherProcess_ReturnsDayNotFound()
    {
        // Arrange: the day is mapped, then another process takes its file away.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        File.Move(directory.File("20191121.bin"), Work.File("moved-away.bin"));

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        ShouldBeDayNotFound(result, MinistryDay);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
    }

    [Fact]
    public async Task GetDayAsync_FileReplacedByAnotherProcess_ReadsTheNewFile()
    {
        // Arrange: the day is mapped, then another process replaces its file with one of other counts. Both files have the same length,
        // and two quick writes may get the same last write time, so the new file's time is set apart.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 3);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        using var replacement = await SyntheticAsync(second, []);
        var path = directory.File(SyntheticName);
        var firstTime = File.GetLastWriteTimeUtc(path);
        File.Move(path, Work.File("moved-away.bin"));
        File.Copy(replacement.CurrentPath, path);
        File.SetLastWriteTimeUtc(path, firstTime.AddMinutes(1));

        // Act
        var result = await store.GetDayAsync(SyntheticDay, Token);

        // Assert
        result.Value.ActiveCount.ShouldBe(3);
        (await FindAsync(store, SyntheticDay, second[2])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task GetDayAsync_DayDeletedByASecondStore_ReturnsDayNotFound()
    {
        // Arrange: the day is mapped and checked once more through its lease (#630), then a second store of the directory, as another
        // process has, deletes it.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        using var second = CreateDiskStore(directory);
        (await second.DeleteDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        ShouldBeDayNotFound(result, MinistryDay);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [active[0]], Token), MinistryDay);
    }

    [Fact]
    public async Task GetDayAsync_DayReplacedByASecondStore_ReadsTheNewDay()
    {
        // Arrange: the day is mapped and checked once more through its lease (#630), then a second store of the directory, as another
        // process has, deletes it and imports a day of other counts. Both files have the same length, and two quick writes may get the
        // same last write time, so the new file's time is set apart.
        var faker = NewFaker();
        var first = Hashes(faker, 1);
        var second = Hashes(faker, 3);
        var (store, directory) = await DiskStoreWithAsync(await SyntheticAsync(first, []));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.GetDayAsync(SyntheticDay, Token)).Value.ActiveCount.ShouldBe(1);
        var path = directory.File(SyntheticName);
        var firstTime = File.GetLastWriteTimeUtc(path);
        using var other = CreateDiskStore(directory);
        (await other.DeleteDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBeTrue();
        (await other.ImportAsync(await SyntheticAsync(second, []), Token)).IsSuccess.ShouldBeTrue();
        File.SetLastWriteTimeUtc(path, firstTime.AddMinutes(1));

        // Act
        var result = await store.GetDayAsync(SyntheticDay, Token);

        // Assert: the next GetDayAsync switches to the new day, and so do the lookups after it.
        result.Value.ActiveCount.ShouldBe(3);
        (await FindAsync(store, SyntheticDay, second[2])).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, first[0])).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task GetDayAsync_FileShorterThanItsHeader_ReturnsHeaderInvalid()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), new byte[4095], Token);

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
    }

    [Fact]
    public async Task GetDayAsync_DamagedHeader_ReturnsHeaderInvalid()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), new byte[8192], Token);

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
    }

    [Fact]
    public async Task GetDayAsync_FileOfAnotherDay_ReturnsDateMismatch()
    {
        // Arrange
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        File.Copy(directory.File("20191121.bin"), directory.File("20191122.bin"));

        // Act
        var result = await store.GetDayAsync(MinistryDay.AddDays(1), Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        (error.ExpectedDate, error.ActualDate).ShouldBe((MinistryDay.AddDays(1), MinistryDay));
        MappedFiles.ShouldBeReleased(directory.File("20191122.bin"));
    }

    [Fact]
    public async Task GetDayAsync_FileOfAnotherLength_ReturnsCountMismatch()
    {
        // Arrange
        var bytes = await StoredMinistryBytesAsync();
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), bytes.AsSpan(0, bytes.Length - 1).ToArray(), Token);

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileCountMismatchError>();
        (error.ExpectedLength, error.ActualLength).ShouldBe((bytes.LongLength, bytes.LongLength - 1));
    }

    [Fact]
    public async Task GetDayAsync_InvalidMaskWithItsChecksums_ReturnsHeaderInvalid()
    {
        // Arrange: the checksums written anew, so the opening's check of the masks' blocks passes and the masks' own check runs.
        var bytes = await StoredMinistryBytesAsync();
        bytes[LayoutOf(bytes).MasksOffset + 25] = (byte)'Z';
        DayCorruptions.RewriteChecksum(bytes);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), bytes, Token);

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
    }

    [Fact]
    public async Task GetDayAsync_MaskChangedOnDisk_ReturnsBlockDamagedAtTheMasksBlock()
    {
        // Arrange: without new checksums, the opening finds the block of the masks damaged before it reads them.
        var bytes = await StoredMinistryBytesAsync();
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        var path = directory.File("20191121.bin");
        await File.WriteAllBytesAsync(path, bytes, Token);
        var offset = Layout(path).MasksOffset + 25;
        Overwrite(path, offset, [(byte)'Z']);

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(DayCorruptions.BlockOf(offset));
        error.Message.ShouldContain("masks");
    }

    [Fact]
    public async Task GetDayAsync_FileChangedAfterImport_ReturnsChecksumMismatchUntilTheFileIsReplaced()
    {
        // Arrange
        var good = await StoredMinistryBytesAsync();
        var (store, _, path) = await DamagedStoreAsync(WhiteListFlatFileDamagedDay.Keep);
        var openings = CountOpenings(store);

        // Act
        var first = await store.GetDayAsync(MinistryDay, Token);
        var second = await store.GetDayAsync(MinistryDay, Token);
        var damagedTime = File.GetLastWriteTimeUtc(path);
        await File.WriteAllBytesAsync(path, good, Token);
        File.SetLastWriteTimeUtc(path, damagedTime.AddMinutes(1));
        var replaced = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        ShouldBeDamaged(first);
        second.Errors.ShouldHaveSingleItem().ShouldBeSameAs(first.Errors[0]);
        replaced.Value.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        openings.Value.ShouldBe(2);
    }

    [Fact]
    public async Task GetDayAsync_DayMappedAndTokenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange: the info of a mapped day would complete at once, but the token is checked first.
        var (store, _) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var info = store.GetDayAsync(MinistryDay, cancellation.Token);

        // Assert
        info.IsCanceled.ShouldBeTrue();
        await Should.ThrowAsync<OperationCanceledException>(() => info);
    }
}
