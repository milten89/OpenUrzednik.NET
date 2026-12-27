using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

public sealed class WhiteListFlatFileNewestDaysRetentionPolicyTest
{
    private static DateTime D(int day, int hour = 0) => new(2026, 12, day, hour, 0, 0);

    private static WhiteListFlatFileRetentionContext Context(DateTime? added, params DateTime[] stored)
        => new(stored, added, WhiteListFlatFileRetentionReason.Refresh);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_MaxDaysBelowOne_ThrowsArgumentOutOfRangeException(int maxDays)
    {
        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(() => new WhiteListFlatFileNewestDaysRetentionPolicy(maxDays));

        // Assert
        exception.ParamName.ShouldBe("maxDays");
        exception.ActualValue.ShouldBe(maxDays);
    }

    [Fact]
    public void SelectDaysToDelete_NullContext_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileNewestDaysRetentionPolicy(2).SelectDaysToDelete(null!)).ParamName.ShouldBe("context");
    }

    [Fact]
    public void SelectDaysToDelete_NothingAdded_DeletesNothing()
    {
        // Act & Assert
        new WhiteListFlatFileNewestDaysRetentionPolicy(1).SelectDaysToDelete(Context(null, D(10), D(11), D(12))).ShouldBeEmpty();
    }

    [Fact]
    public void SelectDaysToDelete_NewestDayAdded_KeepsTheNewestDays()
    {
        // Act
        var deleted = new WhiteListFlatFileNewestDaysRetentionPolicy(2).SelectDaysToDelete(Context(D(12), D(9), D(10), D(11), D(12)));

        // Assert
        deleted.ShouldBe([D(10), D(9)], ignoreOrder: true);
    }

    [Fact]
    public void SelectDaysToDelete_OneDayKept_DeletesEveryOtherDay()
    {
        // Act & Assert
        new WhiteListFlatFileNewestDaysRetentionPolicy(1).SelectDaysToDelete(Context(D(12), D(10), D(11), D(12)))
            .ShouldBe([D(11), D(10)], ignoreOrder: true);
    }

    [Fact]
    public void SelectDaysToDelete_FewerDaysThanKept_DeletesNothing()
    {
        // Act & Assert
        new WhiteListFlatFileNewestDaysRetentionPolicy(3).SelectDaysToDelete(Context(D(12), D(10), D(11), D(12))).ShouldBeEmpty();
    }

    [Fact]
    public void SelectDaysToDelete_OlderDayRestored_DeletesNothing()
    {
        // Act & Assert: the example of the class remarks, restoring 07.12 into [10.12, 11.12].
        new WhiteListFlatFileNewestDaysRetentionPolicy(1).SelectDaysToDelete(
            new WhiteListFlatFileRetentionContext([D(7), D(10), D(11)], D(7), WhiteListFlatFileRetentionReason.Restore)).ShouldBeEmpty();
    }

    [Fact]
    public void SelectDaysToDelete_TimesOfDay_ComparesDatesAndReturnsMidnights()
    {
        // Act
        var deleted = new WhiteListFlatFileNewestDaysRetentionPolicy(2).SelectDaysToDelete(Context(D(12, 15), D(10, 8), D(10), D(11, 23), D(12, 1)));

        // Assert: 10.12 once, at midnight; 11.12 stays with the added 12.12.
        deleted.ShouldBe([D(10)]);
    }
}
