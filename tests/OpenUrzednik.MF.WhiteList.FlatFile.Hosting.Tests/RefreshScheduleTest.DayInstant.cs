using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class RefreshScheduleTest
{
    [Theory]
    [InlineData(2019, 11, 21, 0, 5, "2019-11-20T23:05:00+00:00")] // Winter time (CET).
    [InlineData(2027, 7, 1, 0, 5, "2027-06-30T22:05:00+00:00")] // Summer time (CEST).
    [InlineData(2027, 7, 1, 23, 59, "2027-07-01T21:59:00+00:00")]
    [InlineData(2027, 3, 28, 1, 59, "2027-03-28T00:59:00+00:00")] // Daylight saving time starts at 02:00: the last minute before it.
    [InlineData(2027, 3, 28, 2, 0, "2027-03-28T01:00:00+00:00")] // 02:00–02:59 doesn't exist: an hour later, the same instant as 03:00.
    [InlineData(2027, 3, 28, 2, 30, "2027-03-28T01:30:00+00:00")]
    [InlineData(2027, 3, 28, 3, 0, "2027-03-28T01:00:00+00:00")]
    [InlineData(2027, 10, 31, 1, 59, "2027-10-30T23:59:00+00:00")] // It ends at 03:00 CEST: 02:00–02:59 comes twice.
    [InlineData(2027, 10, 31, 2, 30, "2027-10-31T01:30:00+00:00")] // The second occurrence, at the standard offset.
    [InlineData(2027, 10, 31, 3, 0, "2027-10-31T02:00:00+00:00")]
    public void DayInstant_WarsawTime_IsTheInstantOfThatTime(int year, int month, int day, int hours, int minutes, string expected)
    {
        // Act
        var instant = RefreshSchedule.DayInstant(new DateOnly(year, month, day), new TimeSpan(hours, minutes, 0));

        // Assert
        instant.ToUniversalTime().ShouldBe(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }
}
