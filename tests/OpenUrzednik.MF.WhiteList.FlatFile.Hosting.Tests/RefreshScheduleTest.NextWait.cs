using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class RefreshScheduleTest
{
    [Theory]
    [InlineData(-TimeSpan.TicksPerDay, 0)]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, TimeSpan.TicksPerMillisecond)] // A timer counts whole milliseconds: rounded up.
    [InlineData(TimeSpan.TicksPerMillisecond, TimeSpan.TicksPerMillisecond)]
    [InlineData(TimeSpan.TicksPerMillisecond + 1, 2 * TimeSpan.TicksPerMillisecond)]
    [InlineData(TimeSpan.TicksPerHour, TimeSpan.TicksPerHour)]
    [InlineData(TimeSpan.TicksPerHour + 1, TimeSpan.TicksPerHour)] // At most an hour.
    [InlineData(400 * TimeSpan.TicksPerDay, TimeSpan.TicksPerHour)]
    public void NextWait_TimeLeft_IsInWholeMillisecondsUpToAnHour(long ticksLeft, long expectedTicks)
    {
        // Act
        var wait = RefreshSchedule.NextWait(Now.AddTicks(ticksLeft), Now);

        // Assert
        wait.ShouldBe(TimeSpan.FromTicks(expectedTicks));
    }
}
