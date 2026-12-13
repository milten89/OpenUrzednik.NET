using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class DayDateTest
{
    [Theory]
    [InlineData(2026, 12, 12, 20261212)]
    [InlineData(1, 1, 1, 10101)]
    [InlineData(9999, 12, 31, 99991231)]
    public void ToNumber_Date_IsYearMonthDay(int year, int month, int day, int expected)
    {
        // Act & Assert
        DayDate.ToNumber(new DateOnly(year, month, day)).ShouldBe(expected);
    }

    [Theory]
    [InlineData(20261212, 2026, 12, 12)]
    [InlineData(10101, 1, 1, 1)]
    [InlineData(99991231, 9999, 12, 31)]
    [InlineData(20240229, 2024, 2, 29)]
    [InlineData(20261131 - 1, 2026, 11, 30)]
    public void TryFromNumber_ValidDay_ReturnsIt(int number, int year, int month, int day)
    {
        // Act
        var parsed = DayDate.TryFromNumber(number, out var date);

        // Assert
        parsed.ShouldBeTrue();
        date.ShouldBe(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-20261212)]
    [InlineData(101)]
    [InlineData(100000101)]
    [InlineData(20260012)]
    [InlineData(20261312)]
    [InlineData(20261200)]
    [InlineData(20261131)]
    [InlineData(20250229)]
    [InlineData(20261232)]
    public void TryFromNumber_InvalidDay_ReturnsFalse(int number)
    {
        // Act
        var parsed = DayDate.TryFromNumber(number, out var date);

        // Assert
        parsed.ShouldBeFalse();
        date.ShouldBe(default);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("5000", 5000)]
    [InlineData("20261212", 20261212)]
    [InlineData("999999999", 999999999)]
    [InlineData("0123456789", -1)]
    [InlineData("", -1)]
    [InlineData("12a4", -1)]
    [InlineData("-500", -1)]
    [InlineData("+500", -1)]
    [InlineData(" 500", -1)]
    [InlineData("/", -1)]
    [InlineData(":", -1)]
    public void TryParseDigits_Text_ParsesOnlyDigits(string text, int expected)
    {
        // Act
        var parsed = DayDate.TryParseDigits(Encoding.ASCII.GetBytes(text), out var value);

        // Assert
        parsed.ShouldBe(expected >= 0);
        if (parsed)
            value.ShouldBe(expected);
    }
}
