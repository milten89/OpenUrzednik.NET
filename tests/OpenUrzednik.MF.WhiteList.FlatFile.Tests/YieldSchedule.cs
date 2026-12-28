namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Which async call, counted across every <see cref="YieldingStream"/> that shares the schedule, completes late: only call number
/// <see cref="YieldAt"/> (from 1), or none with 0. <see cref="Calls"/> counts them, so a run with 0 finds how many there are, and
/// <see cref="ContextAtYield"/> shows that the late call still started on the caller's context. A schedule that is <paramref name="held"/>
/// keeps the late call open until <see cref="Release"/>, instead of a short delay: the caller releases it once the call has returned its
/// unfinished task, so the awaiter is registered for sure, and a run needs no timer.
/// </summary>
internal sealed class YieldSchedule(int yieldAt, bool held = false)
{
    private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;

    public int YieldAt => yieldAt;

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Gets the synchronization context the late call started on.</summary>
    public SynchronizationContext? ContextAtYield { get; private set; }

    /// <summary>Gets whether the late call waits for <see cref="Release"/> instead of a delay.</summary>
    public bool Held => held;

    /// <summary>Gets a task that completes on <see cref="Release"/>.</summary>
    public Task Released => _release.Task;

    /// <summary>Lets the held late call go on; harmless when there is none, or when called again.</summary>
    public void Release() => _release.TrySetResult(true);

    /// <summary>Counts a call; true when it is the one to complete late.</summary>
    public bool Next()
    {
        if (Interlocked.Increment(ref _calls) != yieldAt)
            return false;

        ContextAtYield = SynchronizationContext.Current;
        return true;
    }
}
