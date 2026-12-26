namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// The token one request runs on: the caller's token, also cancelled once the request deadline passes on the client's
/// <see cref="TimeProvider"/>, so a test drives the deadline with <c>FakeTimeProvider</c>. Without a deadline it is the caller's
/// token itself, and nothing is allocated.
/// </summary>
internal readonly struct RequestDeadline : IDisposable
{
    private readonly CancellationTokenSource? _source;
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

        var source = CreateSource(timeout.GetValueOrDefault(), timeProvider);
        _source = source;
        // The caller's cancellation reaches the request as through a linked source, without allocating a second source.
        _callerRegistration = cancellationToken.Register(static state => ((CancellationTokenSource)state!).Cancel(), source);
        Token = source.Token;
    }

    /// <summary>Gets the token the request runs on.</summary>
    internal CancellationToken Token { get; }

    /// <summary>Stops the deadline. The registration goes first, so a later cancellation by the caller can't reach the disposed source.</summary>
    public void Dispose()
    {
        _callerRegistration.Dispose();
        _source?.Dispose();
    }

    // .NET's constructor; on netstandard2.0, Microsoft.Bcl.TimeProvider's equivalent (TimeProviderTaskExtensions).
    private static CancellationTokenSource CreateSource(TimeSpan delay, TimeProvider timeProvider)
#if NET
        => new(delay, timeProvider);
#else
        => timeProvider.CreateCancellationTokenSource(delay);
#endif
}
