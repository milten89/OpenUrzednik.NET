using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class RefreshScheduleTest
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(4, 40)]
    [InlineData(5, 60)]
    [InlineData(12, 60)]
    [InlineData(int.MaxValue, 60)]
    public void RetryDelay_Defaults_DoublesUpToTheMaximum(int failures, int expectedMinutes)
    {
        // Act
        var delay = RefreshSchedule.RetryDelay(new WhiteListFlatFileDailyRefreshOptions(), failures);

        // Assert
        delay.ShouldBe(TimeSpan.FromMinutes(expectedMinutes));
    }

    [Theory]
    [InlineData(11, 1024)] // 1 minute doubled 10 times: 17 hours 4 minutes, below the maximum.
    [InlineData(12, 1440)] // Doubled 11 times it would pass a day: the maximum.
    [InlineData(1000, 1440)]
    public void RetryDelay_SmallestDelayAndLargestMaximum_ReachesTheMaximumWithoutOverflow(int failures, int expectedMinutes)
    {
        // Arrange
        var options = new WhiteListFlatFileDailyRefreshOptions { RetryDelay = TimeSpan.FromMinutes(1), MaxRetryDelay = TimeSpan.FromDays(1) };

        // Act
        var delay = RefreshSchedule.RetryDelay(options, failures);

        // Assert
        delay.ShouldBe(TimeSpan.FromMinutes(expectedMinutes));
    }

    [Fact]
    public void RetryDelay_LargestDelay_StaysAtIt()
    {
        // Arrange
        var options = new WhiteListFlatFileDailyRefreshOptions { RetryDelay = TimeSpan.FromDays(1), MaxRetryDelay = TimeSpan.FromDays(1) };

        // Act
        var delay = RefreshSchedule.RetryDelay(options, int.MaxValue);

        // Assert
        delay.ShouldBe(TimeSpan.FromDays(1));
    }
}
