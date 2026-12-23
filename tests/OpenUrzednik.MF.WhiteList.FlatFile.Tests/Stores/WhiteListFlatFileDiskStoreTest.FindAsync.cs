using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task FindAsync_ActiveIndexDamaged_ReturnsHeaderInvalid()
    {
        // Arrange: every slot past the list's end.
        var (active, _) = await MinistryHashesAsync();
        var bytes = await StoredMinistryBytesAsync();
        var store = CreateDiskStore(out var directory);
        var path = directory.File("20191121.bin");
        File.WriteAllBytes(path, bytes);
        Overwrite(path, Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, FlatFile.Binary.BinaryDayFormat.IndexLength).ToArray());

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task FindAsync_ExemptIndexDamaged_ReturnsHeaderInvalid()
    {
        // Arrange: a slot whose bucket ends before it starts.
        var (_, exempt) = await MinistryHashesAsync();
        var bytes = await StoredMinistryBytesAsync();
        var store = CreateDiskStore(out var directory);
        var path = directory.File("20191121.bin");
        File.WriteAllBytes(path, bytes);
        var exemptBytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(exemptBytes);
        var slot = (exemptBytes[0] << 8) | exemptBytes[1];
        Overwrite(path, Layout(path).ExemptIndexOffset + (slot * 4L), [2, 0, 0, 0, 1, 0, 0, 0]);

        // Act
        var result = await store.FindAsync(MinistryDay, [exempt[0]], Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    public async Task FindAsync_DisposedStore_ThrowsObjectDisposedException()
    {
        // Arrange
        var store = CreateDiskStore(out _);
        store.Dispose();

        // Act & Assert
        Should.Throw<ObjectDisposedException>(() => { _ = store.FindAsync(MinistryDay, [default], Token); });
        Should.Throw<ObjectDisposedException>(() => { _ = store.GetDayAsync(MinistryDay, Token); });
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ListDaysAsync(Token));
        await Should.ThrowAsync<ObjectDisposedException>(() => store.DeleteDayAsync(MinistryDay, Token));
        await Should.ThrowAsync<ObjectDisposedException>(async () => await store.ImportAsync(await MinistryAsync(), Token));
    }

    [Fact]
    public async Task FindAsync_DayFound_KeepsItMappedForTheNextLookup()
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        MappedFiles.ShouldBeHeld(directory.File("20191121.bin"));
    }

    [Fact]
    public async Task FindAsync_FileMovedAwayByAnotherProcess_AnswersFromTheMappedDay()
    {
        // Arrange: a lookup doesn't check the file again (GetDayAsync and the store's own writes do).
        var (active, _) = await MinistryHashesAsync();
        var (store, directory) = await DiskStoreWithAsync(await MinistryAsync());
        (await store.FindAsync(MinistryDay, [active[0]], Token)).IsSuccess.ShouldBeTrue();
        File.Move(directory.File("20191121.bin"), Work.File("moved-away.bin"));

        // Act
        var result = await store.FindAsync(MinistryDay, [active[1]], Token);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }
}
