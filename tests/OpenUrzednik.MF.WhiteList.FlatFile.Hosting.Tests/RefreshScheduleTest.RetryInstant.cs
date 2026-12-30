using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class RefreshScheduleTest
{
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NextDay = new(2019, 11, 21, 23, 5, 0, TimeSpan.Zero);

    [Fact]
    public void RetryInstant_NoRetryAfter_IsAfterTheDelay()
    {
        // Act
        var instant = RefreshSchedule.RetryInstant(Now, TimeSpan.FromMinutes(5), retryAfter: null, NextDay);

        // Assert
        instant.ShouldBe(Now.AddMinutes(5));
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(6, 6)]
    public void RetryInstant_RetryAfter_IsAfterTheLongerWait(int retryAfterMinutes, int expectedMinutes)
    {
        // Act
        var instant = RefreshSchedule.RetryInstant(Now, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(retryAfterMinutes), NextDay);

        // Assert
        instant.ShouldBe(Now.AddMinutes(expectedMinutes));
    }

    [Theory]
    [InlineData(12 * 60 + 4, 12 * 60 + 4)]
    [InlineData(12 * 60 + 5, 12 * 60 + 5)]
    [InlineData(12 * 60 + 6, 12 * 60 + 5)]
    public void RetryInstant_WaitReachingTheNextDay_IsAtMostTheNextDaysFirstAttempt(int delayMinutes, int expectedMinutes)
    {
        // Act
        var instant = RefreshSchedule.RetryInstant(Now, TimeSpan.FromMinutes(delayMinutes), retryAfter: null, NextDay);

        // Assert
        instant.ShouldBe(Now.AddMinutes(expectedMinutes));
    }

    [Fact]
    public void RetryInstant_HugeRetryAfter_IsTheNextDaysFirstAttempt()
    {
        // Act
        var instant = RefreshSchedule.RetryInstant(Now, TimeSpan.FromMinutes(5), TimeSpan.MaxValue, NextDay);

        // Assert
        instant.ShouldBe(NextDay);
    }

    [Fact]
    public void RetryInstant_NextDayAlreadyPassed_IsTheNextDaysFirstAttempt()
    {
        // Act
        var instant = RefreshSchedule.RetryInstant(NextDay.AddMinutes(10), TimeSpan.FromMinutes(5), retryAfter: null, NextDay);

        // Assert
        instant.ShouldBe(NextDay);
    }
}
