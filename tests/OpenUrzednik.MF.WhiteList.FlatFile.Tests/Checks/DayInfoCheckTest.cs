using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public class DayInfoCheckTest
{
    private static readonly DateOnly Day = new(2026, 12, 12);

    [Theory]
    [InlineData(1)]
    [InlineData(5000)]
    [InlineData(100_000)]
    public void Check_InfoOfTheDay_IsNull(int rounds)
    {
        // Act & Assert
        DayInfoCheck.Check(Info(rounds: rounds, masks: ["XX10101423YYYYYYYYYYYYYYYY"]), Day).ShouldBeNull();
    }

    [Fact]
    public void Check_TimeOfDay_IsIgnored()
    {
        // Act & Assert
        DayInfoCheck.Check(Info(date: new DateTime(2026, 12, 12, 23, 59, 0, DateTimeKind.Utc)), Day).ShouldBeNull();
    }

    [Fact]
    public void Check_AnotherDay_IsADateMismatch()
    {
        // Act
        var error = DayInfoCheck.Check(Info(date: new DateTime(2026, 12, 11)), Day);

        // Assert
        var mismatch = error.ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        mismatch.ExpectedDate.ShouldBe(new DateTime(2026, 12, 12));
        mismatch.ActualDate.ShouldBe(new DateTime(2026, 12, 11));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100_001)]
    public void Check_RoundsOutOfTheLimits_IsAnInvalidHeader(int rounds)
    {
        // Act
        var error = DayInfoCheck.Check(Info(rounds: rounds), Day);

        // Assert
        error.ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("transformationCount");
    }

    [Fact]
    public void Check_TenThousandMasks_IsNull()
    {
        // Act & Assert
        DayInfoCheck.Check(Info(masks: Enumerable.Repeat("XX10101423YYYYYYYYYYYYYYYY", 10_000).ToArray()), Day).ShouldBeNull();
    }

    [Fact]
    public void Check_MoreMasksThanTheLimit_IsAnInvalidHeader()
    {
        // Act
        var error = DayInfoCheck.Check(Info(masks: Enumerable.Repeat("XX10101423YYYYYYYYYYYYYYYY", 10_001).ToArray()), Day);

        // Assert
        error.ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("maskCount");
    }

    [Theory]
    [InlineData("XX10101423YYYYYYYYYYYYYYY")]
    [InlineData("XX10101423YYYYYYYYYYYYYYYYY")]
    [InlineData("xx10101423YYYYYYYYYYYYYYYY")]
    [InlineData("XX10101423YYYYYYYYYYYYYYY/")]
    [InlineData("XX10101423YYYYYYYYYYYYYYY:")]
    [InlineData("")]
    [InlineData(null)]
    public void Check_InvalidMask_IsAnInvalidHeader(string? mask)
    {
        // Act
        var error = DayInfoCheck.Check(Info(masks: ["XX10101423YYYYYYYYYYYYYYYY", mask!]), Day);

        // Assert
        error.ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
    }

    private static WhiteListFlatFileDayInfo Info(DateTime? date = null, int rounds = 5000, string[]? masks = null)
        => new(date ?? new DateTime(2026, 12, 12), rounds, masks ?? [], 10, 2);
}
