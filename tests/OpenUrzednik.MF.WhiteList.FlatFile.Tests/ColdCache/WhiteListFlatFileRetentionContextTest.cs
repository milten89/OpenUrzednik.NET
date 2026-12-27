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
}
