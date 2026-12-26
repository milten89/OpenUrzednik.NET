namespace OpenUrzednik.TestCommon;

/// <summary>
/// A <see cref="CancellationTokenSource"/> cancelled after a delay on a <see cref="TimeProvider"/>, with one name on every test target
/// (<c>new CancellationTokenSource(TimeSpan)</c> and <c>CancelAfter</c> are banned, BannedSymbols.Time.txt).
/// </summary>
public static class TimeProviderCancellation
{
    /// <summary>
    /// Creates a source that <paramref name="timeProvider"/> cancels once <paramref name="delay"/> has passed on it: .NET's
    /// <c>CancellationTokenSource(TimeSpan, TimeProvider)</c>, or Microsoft.Bcl.TimeProvider's equivalent on .NET Framework.
    /// </summary>
    /// <param name="timeProvider">The clock: a <c>FakeTimeProvider</c>, or <see cref="TimeProvider.System"/> where the real clock is the point.</param>
    /// <param name="delay">The time until the source is cancelled.</param>
    /// <returns>The source; the caller disposes it.</returns>
    public static CancellationTokenSource CreateSource(TimeProvider timeProvider, TimeSpan delay)
#if NET
        => new(delay, timeProvider);
#else
        => timeProvider.CreateCancellationTokenSource(delay);
#endif
}
