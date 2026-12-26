namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// The token one request runs on: the caller's token, also cancelled once the request deadline passes on the client's
/// <see cref="TimeProvider"/>, so a test drives the deadline with <c>FakeTimeProvider</c>. Without a deadline it is the caller's
/// token itself, and nothing is allocated.
/// </summary>
internal readonly struct RequestDeadline : IDisposable
{
    private readonly CancellationTokenSource? _source;
#if !NET
    // The timer that cancels _source on netstandard2.0, disposed with it (.NET's source disposes its own).
    private readonly ITimer? _timer;
#endif
    private readonly CancellationTokenRegistration _callerRegistration;

    /// <param name="timeout">The deadline; <see langword="null"/> for none.</param>
    /// <param name="timeProvider">The client's clock, on which the deadline runs.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    internal RequestDeadline(TimeSpan? timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        // HasValue, not `timeout is { } deadline`, so that mutation testing checks the deadline: see RestRequestExecutor's
        // constructor (ADR-0028).
        if (!timeout.HasValue)
        {
            Token = cancellationToken;
            return;
        }

#if NET
        var source = new CancellationTokenSource(timeout.GetValueOrDefault(), timeProvider);
#else
        // Not Microsoft.Bcl.TimeProvider's CreateCancellationTokenSource: for a TimeProvider other than System, it disposes its timer
        // only when the source is cancelled, so a request that finishes in time would keep the timer until the deadline.
        var source = new CancellationTokenSource();
        _timer = timeProvider.CreateTimer(CancelSource, source, timeout.GetValueOrDefault(), Timeout.InfiniteTimeSpan);
#endif
        _source = source;
        // The caller's cancellation reaches the request as through a linked source, without allocating a second source.
        _callerRegistration = cancellationToken.Register(static state => ((CancellationTokenSource)state!).Cancel(), source);
        Token = source.Token;
    }

    /// <summary>Gets the token the request runs on.</summary>
    internal CancellationToken Token { get; }

    /// <summary>
    /// Stops the deadline. The timer and the registration go first, so neither the deadline nor a later cancellation by the caller
    /// reaches the disposed source.
    /// </summary>
    public void Dispose()
    {
#if !NET
        _timer?.Dispose();
#endif
        _callerRegistration.Dispose();
        _source?.Dispose();
    }
#if !NET

    // As Microsoft.Bcl.TimeProvider's timer callback: a timer already running when Dispose disposed it may find the source disposed.
    private static void CancelSource(object? state)
    {
        try
        {
            ((CancellationTokenSource)state!).Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The request ended first: nothing is left to cancel.
        }
    }
#endif
}
