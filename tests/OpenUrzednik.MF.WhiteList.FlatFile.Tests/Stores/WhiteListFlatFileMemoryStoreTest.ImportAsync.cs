using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    public async Task ImportAsync_DisposedDay_ThrowsObjectDisposedException()
    {
        // Arrange
        var day = await MinistryAsync();
        day.Dispose();
        var store = CreateStore();

        // Act & Assert
        await Should.ThrowAsync<ObjectDisposedException>(() => store.ImportAsync(day, Token));
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_WorkingFile_StaysWithTheDay()
    {
        // Arrange
        var day = await MinistryAsync();
        var store = CreateStore();

        // Act
        await store.ImportAsync(day, Token);

        // Assert: the memory store copies the hashes; the day keeps and later deletes its file.
        File.Exists(day.CurrentPath).ShouldBeTrue();
        day.Dispose();
        File.Exists(day.CurrentPath).ShouldBeFalse();
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();
    }
}
