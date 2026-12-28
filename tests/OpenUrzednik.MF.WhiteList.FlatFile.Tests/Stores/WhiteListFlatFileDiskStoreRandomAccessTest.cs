using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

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
    public async Task FindAsync_DamagedFile_ReturnsTheChecksumMismatchAndHandlesTheFileAsTheOptionSays(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: a byte of the active list changed before the first lookup.
        var (store, directory) = await DiskStoreWithMinistryAsync(damagedDay);
        var path = directory.File("20191121.bin");
        var bytes = await File.ReadAllBytesAsync(path, Token);
        bytes[BinaryDayFormat.HeaderLength] ^= 0xFF;
        await File.WriteAllBytesAsync(path, bytes, Token);

        // Act
        var result = await store.FindAsync(MinistryDay, [WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size])], Token);

        // Assert: the check's error, the file kept, removed or renamed as the option says, and none of the day's files left open.
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        var names = directory.Files().Select(Path.GetFileName).ToArray();
        names.Contains("20191121.bin").ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Keep);
        names.Count(name => name!.StartsWith(".damaged-", StringComparison.Ordinal)).ShouldBe(damagedDay == WhiteListFlatFileDamagedDay.Quarantine ? 1 : 0);
        foreach (var file in directory.Files())
            MappedFiles.ShouldBeReleased(file);
    }
}
