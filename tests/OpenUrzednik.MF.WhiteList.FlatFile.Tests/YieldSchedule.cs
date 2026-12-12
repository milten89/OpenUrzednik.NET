namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Which async call, counted across every <see cref="YieldingStream"/> that shares the schedule, completes late: only call number
/// <see cref="YieldAt"/> (from 1), or none with 0. <see cref="Calls"/> counts them, so a run with 0 finds how many there are.
/// </summary>
internal sealed class YieldSchedule(int yieldAt)
{
    private int _calls;

    public int YieldAt => yieldAt;

    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Counts a call; true when it is the one to complete late.</summary>
    public bool Next() => Interlocked.Increment(ref _calls) == yieldAt;
}
