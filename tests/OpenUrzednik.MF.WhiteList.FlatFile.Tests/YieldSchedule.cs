namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Which async call, counted across every <see cref="YieldingStream"/> that shares the schedule, completes late: only call number
/// <see cref="YieldAt"/> (from 1), or none with 0. <see cref="Calls"/> counts them, so a run with 0 finds how many there are, and
/// <see cref="ContextAtYield"/> shows that the late call still started on the caller's context.
/// </summary>
internal sealed class YieldSchedule(int yieldAt)
{
    private int _calls;

    public int YieldAt => yieldAt;

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Gets the synchronization context the late call started on.</summary>
    public SynchronizationContext? ContextAtYield { get; private set; }

    /// <summary>Counts a call; true when it is the one to complete late.</summary>
    public bool Next()
    {
        if (Interlocked.Increment(ref _calls) != yieldAt)
            return false;

        ContextAtYield = SynchronizationContext.Current;
        return true;
    }
}
