using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

// The public constructor lets an app test its own retention policy with the context the refresher would give it.
public sealed class WhiteListFlatFileRetentionContextTest
{
    [Fact]
    public void Constructor_Values_KeepsThem()
    {
        // Arrange
        DateTime[] stored = [new(2026, 12, 10), new(2026, 12, 11)];

        // Act
        var context = new WhiteListFlatFileRetentionContext(stored, new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Restore);

        // Assert
        context.StoredDays.ShouldBeSameAs(stored);
        context.AddedDay.ShouldBe(new DateTime(2026, 12, 11));
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Restore);
    }

    [Fact]
    public void Constructor_NothingAdded_KeepsNull()
    {
        // Act
        var context = new WhiteListFlatFileRetentionContext([], null, WhiteListFlatFileRetentionReason.Refresh);

        // Assert
        context.AddedDay.ShouldBeNull();
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Refresh);
    }

    [Fact]
    public void Constructor_NullStoredDays_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRetentionContext(null!, null, WhiteListFlatFileRetentionReason.Refresh))
            .ParamName.ShouldBe("storedDays");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Constructor_UndefinedReason_ThrowsArgumentOutOfRangeException(int reason)
    {
        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(
            () => new WhiteListFlatFileRetentionContext([], null, (WhiteListFlatFileRetentionReason)reason));

        // Assert
        exception.ParamName.ShouldBe("reason");
        exception.ActualValue.ShouldBe((WhiteListFlatFileRetentionReason)reason);
    }

    // ADR-0029: a public model is a sealed record, and its equality compares the days by value, in order.
    [Fact]
    public void Equals_SameValuesInDifferentLists_IsTrueWithTheSameHashCode()
    {
        // Arrange
        var first = new WhiteListFlatFileRetentionContext([new(2026, 12, 10), new(2026, 12, 11)], new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Refresh);
        var second = new WhiteListFlatFileRetentionContext([new(2026, 12, 10), new(2026, 12, 11)], new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Refresh);

        // Act & Assert
        first.Equals(second).ShouldBeTrue();
        (first == second).ShouldBeTrue();
        first.GetHashCode().ShouldBe(second.GetHashCode());
    }

    [Theory]
    [InlineData(null)]
    public void Equals_Null_IsFalse(WhiteListFlatFileRetentionContext? other)
    {
        // Arrange
        var context = new WhiteListFlatFileRetentionContext([], null, WhiteListFlatFileRetentionReason.Refresh);

        // Act & Assert
        context.Equals(other).ShouldBeFalse();
    }

    [Fact]
    public void Equals_AnyValueDiffers_IsFalse()
    {
        // Arrange
        DateTime[] days = [new(2026, 12, 10), new(2026, 12, 11)];
        var context = new WhiteListFlatFileRetentionContext(days, new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Refresh);

        // Act & Assert
        context.Equals(new WhiteListFlatFileRetentionContext([days[1], days[0]], new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Refresh)).ShouldBeFalse();
        context.Equals(new WhiteListFlatFileRetentionContext([days[0]], new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Refresh)).ShouldBeFalse();
        context.Equals(new WhiteListFlatFileRetentionContext(days, new DateTime(2026, 12, 10), WhiteListFlatFileRetentionReason.Refresh)).ShouldBeFalse();
        context.Equals(new WhiteListFlatFileRetentionContext(days, null, WhiteListFlatFileRetentionReason.Refresh)).ShouldBeFalse();
        context.Equals(new WhiteListFlatFileRetentionContext(days, new DateTime(2026, 12, 11), WhiteListFlatFileRetentionReason.Restore)).ShouldBeFalse();
    }
}
