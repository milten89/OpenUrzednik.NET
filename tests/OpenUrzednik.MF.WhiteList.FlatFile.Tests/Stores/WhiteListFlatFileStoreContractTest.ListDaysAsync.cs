using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public abstract partial class WhiteListFlatFileStoreContractTest
{
    [Fact]
    public async Task ListDaysAsync_TwoDays_ListsThemInOrder()
    {
        // Arrange
        var store = await StoreWithAsync(await SyntheticAsync(Hashes(NewFaker(), 1), []), await MinistryAsync());

        // Act
        var result = await store.ListDaysAsync(Token);

        // Assert
        result.Value.ShouldBe([MinistryDay, SyntheticDay]);
        result.Value.ShouldAllBe(day => day.Kind == DateTimeKind.Unspecified);
    }

    [Fact]
    public async Task ListDaysAsync_NoDays_IsEmpty()
    {
        // Arrange
        var store = CreateStore();

        // Act
        var result = await store.ListDaysAsync(Token);

        // Assert
        result.Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task ListDaysAsync_Cancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => store.ListDaysAsync(Cancelled()));
    }
}
