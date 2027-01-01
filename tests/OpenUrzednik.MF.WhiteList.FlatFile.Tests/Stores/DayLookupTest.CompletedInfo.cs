using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayLookupTest
{
    [Fact]
    public async Task CompletedInfo_AnyRead_ReturnsOneCompletedTaskOfTheDaysInfo()
    {
        // Arrange
        using var lookup = new SetDayLookup([], []);

        // Act
        var first = lookup.CompletedInfo;
        var second = lookup.CompletedInfo;

        // Assert
        second.ShouldBeSameAs(first);
        first.Status.ShouldBe(TaskStatus.RanToCompletion);
        (await first).Value.ShouldBeSameAs(lookup.Info);
    }

    [Fact]
    public void CompletedInfo_AnotherStoredDay_IsThatDaysOwnTask()
    {
        // Arrange: a stored day that takes another's place, with the same info.
        using var day = new SetDayLookup([], []);
        using var replacement = new SetDayLookup([], []);

        // Act & Assert
        replacement.CompletedInfo.ShouldNotBeSameAs(day.CompletedInfo);
    }
}
