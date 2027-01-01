using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    public async Task GetDayAsync_SameDayTwice_ReturnsTheSameCompletedTask()
    {
        // Arrange: a stored day's info never changes, so its calls share one completed task (#631).
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var first = store.GetDayAsync(MinistryDay, Token);
        var second = store.GetDayAsync(MinistryDay, Token);

        // Assert
        second.ShouldBeSameAs(first);
        first.Status.ShouldBe(TaskStatus.RanToCompletion);
        (await first).Value.Date.ShouldBe(MinistryDay);
    }

    [Fact]
    public async Task GetDayAsync_DayDeletedAndImportedAgain_ReturnsTheNewDaysInfo()
    {
        // Arrange: another day of the same date takes the deleted one's place, with other counts.
        var hashes = Hashes(NewFaker(), 3);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], []));
        var old = await store.GetDayAsync(SyntheticDay, Token);
        (await store.DeleteDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBeTrue();
        var deleted = await store.GetDayAsync(SyntheticDay, Token);
        (await store.ImportAsync(await SyntheticAsync(hashes, []), Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await store.GetDayAsync(SyntheticDay, Token);

        // Assert
        old.Value.ActiveCount.ShouldBe(1);
        ShouldBeDayNotFound(deleted, SyntheticDay);
        result.Value.ActiveCount.ShouldBe(3);
    }

#if NET
    [Fact]
    public async Task GetDayAsync_StoredDay_AllocatesNothing()
    {
        // Arrange
        Assert.SkipWhen(OpenUrzednik.TestCommon.ThreadAllocations.UnderStryker, OpenUrzednik.TestCommon.ThreadAllocations.SkippedUnderStryker);
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var allocated = OpenUrzednik.TestCommon.ThreadAllocations.Measure(() => _ = store.GetDayAsync(MinistryDay, Token));

        // Assert
        allocated.ShouldBe(0, "a stored day's info is a completed task the day keeps (#631)");
    }
#endif
}
