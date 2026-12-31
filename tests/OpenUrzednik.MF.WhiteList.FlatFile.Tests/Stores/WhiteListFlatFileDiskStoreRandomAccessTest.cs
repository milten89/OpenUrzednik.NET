using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Runs the store contract (WhiteListFlatFileStoreContractTest) on the disk store with the RandomAccess read method, each store in a temp
// directory of its own, and adds the cases that depend on how it holds the day: the file it keeps open, and the damaged days it removes.
public sealed class WhiteListFlatFileDiskStoreRandomAccessTest : WhiteListFlatFileStoreContractTest
{
    protected override IWhiteListFlatFileStore CreateStore()
    {
        var directory = new TempDirectory();
        Disposables.Add(directory);
        return CreateDiskStore(directory);
    }

    // The fixture disposes the store and the directory.
    private WhiteListFlatFileDiskStore CreateDiskStore(TempDirectory directory, WhiteListFlatFileDamagedDay damagedDay = WhiteListFlatFileDamagedDay.Keep)
    {
        var store = new WhiteListFlatFileDiskStore(
            new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath, DamagedDay = damagedDay, ReadMethod = WhiteListFlatFileReadMethod.RandomAccess },
            new OpenUrzednikTelemetry());
        Disposables.Add(store);
        return store;
    }

    // A store holding the ministry's day; the fixture disposes both.
    private async Task<(WhiteListFlatFileDiskStore Store, TempDirectory Directory)> DiskStoreWithMinistryAsync(
        WhiteListFlatFileDamagedDay damagedDay = WhiteListFlatFileDamagedDay.Keep)
    {
        var directory = new TempDirectory();
        Disposables.Add(directory);
        var store = CreateDiskStore(directory, damagedDay);
        (await store.ImportAsync(await MinistryAsync(), Token)).IsSuccess.ShouldBeTrue();
        return (store, directory);
    }

    [Fact]
    public async Task FindAsync_DayWithDamagedBlocks_FailsTheLookupsOfTheirHashesAndAnswersTheRest()
    {
        // Arrange: a day the refresher imports from a damaged archive (#553), which only the built-in stores get (DamagedDayLookups).
        var (day, active, exempt) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        Disposables.Add(day);
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();

        // Act & Assert
        await DamagedDayLookups.ShouldFailOnlyTheDamagedBlocksAsync(store, SyntheticDay, active, exempt);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test checks behaviour after Dispose.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test checks behaviour after Dispose.")]
    public async Task FindAsync_DayFound_KeepsItsFileOpenUntilTheStoreIsDisposed()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithMinistryAsync();
        var path = directory.File("20191121.bin");

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        MappedFiles.ShouldBeHeld(path);
        store.Dispose();
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task FindAsync_FileMovedAwayByAnotherProcess_AnswersFromTheOpenFile()
    {
        // Arrange: a lookup doesn't check the file again.
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithMinistryAsync();
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        File.Move(directory.File("20191121.bin"), Work.File("moved-away.bin"));

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Keep)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task FindAsync_IndexBlockDamaged_FailsTheLookupsWhoseSlotLiesInItAndHandlesTheFileAsTheOptionSays(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the day of BlockDays in the store's directory, with a byte of the active index's entry 700 changed. The store reads
        // both indexes when it opens the day and checks their blocks then; a lookup whose slot lies in the damaged block reports it.
        var directory = new TempDirectory();
        Disposables.Add(directory);
        var (source, active, _) = await BlockDays.CreateAsync(directory);
        var path = directory.File("20261212.bin");
        File.Move(source, path);
        var damagedByte = BlockDays.Layout(path).ActiveIndexOffset + (700 * sizeof(uint));
        var good = await File.ReadAllBytesAsync(path, Token);
        BlockDays.Overwrite(path, damagedByte, [(byte)(good[damagedByte] ^ 0x01)]);
        using var store = CreateDiskStore(directory, damagedDay);
        var day = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        var inDamagedBlock = new byte[WhiteListFlatFileHash.Size];
        inDamagedBlock[0] = 0x02;
        inDamagedBlock[1] = 0xBC;

        // Act
        var otherBlock = await store.FindAsync(day, [active[10]], Token);
        var damaged = await store.FindAsync(day, [StoreDays.Hash(inDamagedBlock)], Token);
        var after = await store.FindAsync(day, [active[10]], Token);

        // Assert
        otherBlock.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        damaged.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(DayCorruptions.BlockOf(damagedByte));
        if (damagedDay == WhiteListFlatFileDamagedDay.Keep)
            after.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        else
            after.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        var names = directory.Files().Select(Path.GetFileName).ToArray();
        names.Contains("20261212.bin").ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        names.Count(name => name!.StartsWith(".damaged-", StringComparison.Ordinal)).ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Quarantine ? 1 : 0);
        if (damagedDay != WhiteListFlatFileDamagedDay.Keep)
        {
            foreach (var file in directory.Files())
                MappedFiles.ShouldBeReleased(file);
        }
    }
}
