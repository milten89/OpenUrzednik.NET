using Shouldly;

namespace OpenUrzednik.Diagnostics.Tests;

public sealed partial class ActivitySpanTest
{
    [Fact]
    public async Task StopTiming_ThenDispose_KeepsTheEndTimeAndDuration()
    {
        // Arrange: real waits, as the span times itself on the real clock (ADR-0025)
        var span = StartSpan();
        await Task.Delay(TimeSpan.FromMilliseconds(10), TimeProvider.System, TestContext.Current.CancellationToken);

        // Act
        var duration = span.StopTiming();
        await Task.Delay(TimeSpan.FromMilliseconds(30), TimeProvider.System, TestContext.Current.CancellationToken);
        var activity = Stop(span);

        // Assert: Stop() kept the end time StopTiming set, so the later sleep isn't in the trace
        var value = duration.ShouldNotBeNull();
        value.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(5), "the first sleep is in it");
        value.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        activity.Duration.ShouldBe(value);
    }
}
