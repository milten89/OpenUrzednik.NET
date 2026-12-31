using Microsoft.Extensions.Time.Testing;

namespace OpenUrzednik.TestCommon;

/// <summary>
/// A fake clock that also reports each timer's due time as it is created, so a test can wait for the code under test to start waiting,
/// check how long it waits, and advance the clock by exactly that much. <see cref="ShortenTimers"/> makes the timers fire early.
/// </summary>
public sealed class TimerRecordingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
    /// <summary>The due time of each timer created, as requested.</summary>
    public Signals<TimeSpan> Timers { get; } = new();

    /// <summary>When set, the due time each timer gets instead of the requested one.</summary>
    public Func<TimeSpan, TimeSpan>? ShortenTimers { get; set; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, ShortenTimers is null ? dueTime : ShortenTimers(dueTime), period);
        Timers.Add(dueTime);
        return timer;
    }
}
