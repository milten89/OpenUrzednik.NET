using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public abstract partial class WhiteListFlatFileStoreContractTest
{
    [Fact]
    public async Task DeleteDayAsync_StoredDay_RemovesIt()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync(), await SyntheticAsync(Hashes(NewFaker(), 1), []));
        (await store.GetDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.DeleteDayAsync(new DateTime(2019, 11, 21, 12, 0, 0), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        ShouldBeDayNotFound(await store.GetDayAsync(MinistryDay, Token), MinistryDay);
        ShouldBeDayNotFound(await store.FindAsync(MinistryDay, [StoreDays.Hash(FlatFileSamples.HashOf())], Token), MinistryDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([SyntheticDay]);
    }

    [Fact]
    public async Task DeleteDayAsync_MissingDay_ReturnsDayNotFound()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.DeleteDayAsync(SyntheticDay, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(SyntheticDay);
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }

    [Fact]
    public async Task DeleteDayAsync_DeletedTwice_ReturnsDayNotFoundTheSecondTime()
    {
        // Arrange: as when two processes share the store and both delete the day.
        var store = await StoreWithAsync(await MinistryAsync());
        (await store.DeleteDayAsync(MinistryDay, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<Core.Errors.NotFoundError>();
    }

    [Fact]
    public async Task DeleteDayAsync_Cancelled_ThrowsAndKeepsTheDay()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => store.DeleteDayAsync(MinistryDay, Cancelled()));
        (await store.ListDaysAsync(Token)).Value.ShouldBe([MinistryDay]);
    }
}
