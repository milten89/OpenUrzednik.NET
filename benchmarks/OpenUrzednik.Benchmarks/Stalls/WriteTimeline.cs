using System.Diagnostics;

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>
/// The moments of one timed write of a day file (#548), from <see cref="Stopwatch.GetTimestamp"/>: the start, the end of the last
/// write, the flush to the disk, the close and the end. <see cref="TimedWorkFile"/> and <see cref="TimedWriteStream"/> report them.
/// </summary>
internal sealed class WriteTimeline
{
    private long _start;
    private long _lastWrite;
    private long _flushStart;
    private long _flushEnd;
    private long _closeStart;
    private long _closeEnd;
    private long _closing;
    private long _closeTicks;
    private long _end;

    /// <summary>Whether a timed write ran since the last <see cref="Start"/> (BenchmarkDotNet's first iteration setup has none).</summary>
    internal bool Ran => _end != 0;

    internal void Start()
    {
        _lastWrite = _flushStart = _flushEnd = _closeStart = _closeEnd = _closeTicks = _end = 0;
        _start = Stopwatch.GetTimestamp();
    }

    internal void Wrote() => _lastWrite = Stopwatch.GetTimestamp();

    internal void FlushStarted() => _flushStart = Stopwatch.GetTimestamp();

    internal void FlushEnded() => _flushEnd = Stopwatch.GetTimestamp();

    internal void CloseStarted()
    {
        _closing = Stopwatch.GetTimestamp();
        if (_closeStart == 0)
            _closeStart = _closing;
    }

    internal void CloseEnded()
    {
        _closeEnd = Stopwatch.GetTimestamp();
        _closeTicks += _closeEnd - _closing;
    }

    internal void End() => _end = Stopwatch.GetTimestamp();

    /// <summary>Clears the timeline, so an iteration whose write didn't run records nothing.</summary>
    internal void Clear() => _start = _end = 0;

    /// <summary>
    /// The phases in milliseconds. With a timed flush (<see cref="TimedWorkFile"/>): the writes up to the flush, the flush, then what
    /// runs before the close (the restore's check of the file). Without one (<see cref="TimedWriteStream"/>, the JSON decoder): the
    /// writes up to the last one, then the time to the close, which is the writer's flush to the disk (inferred: it is the only work
    /// between the two).
    /// </summary>
    internal WritePhases Phases()
    {
        var timedFlush = _flushStart != 0;
        var writesEnd = timedFlush ? _flushStart : _lastWrite != 0 ? _lastWrite : _closeStart;
        return new WritePhases(
            Total: Milliseconds(_end - _start),
            Write: Milliseconds(writesEnd - _start),
            Flush: Milliseconds(timedFlush ? _flushEnd - _flushStart : _closeStart - writesEnd),
            BeforeClose: timedFlush ? Milliseconds(_closeStart - _flushEnd) : 0,
            Close: Milliseconds(_closeTicks),
            AfterClose: Milliseconds(_end - _closeEnd));
    }

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}

/// <summary>The phases of one timed write, in milliseconds (<see cref="WriteTimeline.Phases"/>).</summary>
internal readonly record struct WritePhases(double Total, double Write, double Flush, double BeforeClose, double Close, double AfterClose);
