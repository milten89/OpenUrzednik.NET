using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileDailyRefreshOptionsValidationTest
{
    [Fact]
    public void Validate_Defaults_Succeed()
    {
        // Arrange
        var options = new WhiteListFlatFileDailyRefreshOptions();

        // Act
        var result = new WhiteListFlatFileDailyRefreshOptionsValidation().Validate(null, options);

        // Assert
        result.Succeeded.ShouldBeTrue();
        options.RefreshTime.ShouldBe(new TimeSpan(0, 5, 0));
        options.RetryDelay.ShouldBe(TimeSpan.FromMinutes(5));
        options.MaxRetryDelay.ShouldBe(TimeSpan.FromHours(1));
        options.MaxRefreshAttempts.ShouldBe(12);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(TimeSpan.TicksPerDay - 1)]
    public void Validate_RefreshTimeWithinTheDay_Succeeds(long ticks)
    {
        // Act
        var result = Validate(options => options.RefreshTime = TimeSpan.FromTicks(ticks));

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(-1L, "-00:00:00.0000001")]
    [InlineData(TimeSpan.TicksPerDay, "1.00:00:00")]
    public void Validate_RefreshTimeOutsideTheDay_Fails(long ticks, string shown)
    {
        // Act
        var result = Validate(options => options.RefreshTime = TimeSpan.FromTicks(ticks));

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe(
            $"Invalid MF White List flat file daily refresh time: {shown}. It must be at least 00:00:00 and less than 1.00:00:00.");
    }

    [Fact]
    public void Validate_MaxRetryDelayOfADay_Succeeds()
    {
        // Act
        var result = Validate(options => options.MaxRetryDelay = TimeSpan.FromDays(1));

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_MaxRetryDelayOverADay_Fails()
    {
        // Act
        var result = Validate(options => options.MaxRetryDelay = TimeSpan.FromDays(1) + TimeSpan.FromTicks(1));

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe(
            "Invalid MF White List flat file daily refresh maximum retry delay: 1.00:00:00.0000001. It must be at most 1.00:00:00.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]
    public void Validate_RetryDelayFromAMinuteToTheMaximum_Succeeds(int minutes)
    {
        // Act
        var result = Validate(options => options.RetryDelay = TimeSpan.FromMinutes(minutes));

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(TimeSpan.TicksPerMinute - 1, "00:00:59.9999999")]
    [InlineData(TimeSpan.TicksPerHour + 1, "01:00:00.0000001")]
    public void Validate_RetryDelayOutOfItsRange_Fails(long ticks, string shown)
    {
        // Act
        var result = Validate(options => options.RetryDelay = TimeSpan.FromTicks(ticks));

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe(
            $"Invalid MF White List flat file daily refresh retry delay: {shown}. It must be at least 00:01:00 and at most the maximum retry delay (01:00:00).");
    }

    [Fact]
    public void Validate_MaxRefreshAttemptsOfOne_Succeeds()
    {
        // Act
        var result = Validate(options => options.MaxRefreshAttempts = 1);

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_NoRefreshAttempts_Fails()
    {
        // Act
        var result = Validate(options => options.MaxRefreshAttempts = 0);

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldBe("Invalid MF White List flat file daily refresh attempts: 0. It must be at least 1.");
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(Action<WhiteListFlatFileDailyRefreshOptions> configure)
    {
        var options = new WhiteListFlatFileDailyRefreshOptions();
        configure(options);
        return new WhiteListFlatFileDailyRefreshOptionsValidation().Validate("tenant", options);
    }
}
