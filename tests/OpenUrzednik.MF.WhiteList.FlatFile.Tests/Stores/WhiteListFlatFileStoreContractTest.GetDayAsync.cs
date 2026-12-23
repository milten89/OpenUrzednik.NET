using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public abstract partial class WhiteListFlatFileStoreContractTest
{
    [Fact]
    public async Task GetDayAsync_ImportedDay_ReturnsItsInfo()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.GetDayAsync(MinistryDay, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileDayInfo(MinistryDay, 5000, [ArchiveFixtures.Mask], ArchiveFixtures.ActiveCount, ArchiveFixtures.ExemptCount));
        result.Value.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
    }

    [Fact]
    public async Task GetDayAsync_TimeOfDay_IsIgnored()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.GetDayAsync(new DateTime(2019, 11, 21, 23, 59, 59, DateTimeKind.Utc), Token);

        // Assert
        result.Value.Date.ShouldBe(MinistryDay);
    }

    [Fact]
    public async Task GetDayAsync_MissingDay_ReturnsDayNotFound()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.GetDayAsync(MinistryDay.AddDays(1), Token);

        // Assert
        ShouldBeDayNotFound(result, MinistryDay.AddDays(1));
    }

    [Fact]
    public async Task GetDayAsync_Cancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => store.GetDayAsync(MinistryDay, Cancelled()));
    }
}
