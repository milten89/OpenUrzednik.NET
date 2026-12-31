using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Which async call, counted across every <see cref="YieldingStream"/> (or <c>Late</c> dependency of the refresher) that shares the
/// schedule, completes late: only call number <see cref="YieldAt"/> (from 1), or none with 0. <see cref="Calls"/> counts them, so a run
/// with 0 finds how many there are, and <see cref="ContextAtYield"/> shows that the late call still started on the caller's context.
/// The late call stays open until <see cref="Release"/>, never for a time: <see cref="CountPostsAsync"/> releases it once the call under
/// test has returned its unfinished task, so the awaiter is registered for sure and a run needs no timer (#575).
/// </summary>
internal sealed class YieldSchedule(int yieldAt)
{
    private readonly TaskCompletionSource<bool> _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _calls;

    public int YieldAt => yieldAt;

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Gets the synchronization context the late call started on.</summary>
    public SynchronizationContext? ContextAtYield { get; private set; }

    /// <summary>Gets a task that completes on <see cref="Release"/>.</summary>
    public Task Released => _release.Task;

    /// <summary>
    /// Starts <paramref name="call"/> on a <see cref="CountingSynchronizationContext"/>, releases the late call of each schedule once
    /// <paramref name="call"/> has returned its task, and returns how many continuations were posted to the context.
    /// </summary>
    /// <remarks>
    /// A late call that the call under test makes on the context, before it returns, is still open when its await checks it, so that
    /// await suspends; the release comes after, also when the call throws.
    /// </remarks>
    public static Task<int> CountPostsAsync(Func<Task> call, params YieldSchedule[] schedules)
        => CountingSynchronizationContext.CountPostsAsync(() =>
        {
            try
            {
                return call();
            }
            finally
            {
                foreach (var schedule in schedules)
                    schedule.Release();
            }
        });

    /// <summary>Lets the late call go on; harmless when there is none, or when called again.</summary>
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
