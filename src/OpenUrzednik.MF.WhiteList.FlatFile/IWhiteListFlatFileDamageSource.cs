namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A hot store that reports a damaged stored day as it finds it (ADR-0027, #554), so the app can have
/// <see cref="IWhiteListFlatFileRefresher.RepairAsync"/> bring the day back whole. Check for it with <c>is</c>:
/// <see cref="WhiteListFlatFileDiskStore"/> implements it, <see cref="WhiteListFlatFileMemoryStore"/> doesn't (it checks no stored
/// days). The hosting package (<c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting</c>) connects it to the repair; without that package, an app
/// subscribes itself.
/// </summary>
/// <remarks>
/// A store that implements it keeps serving the day's undamaged parts, and the lookup that finds the damage still returns its error: the
/// event adds a report, it doesn't change an answer. It reports only the damage this store instance finds, so a process doesn't hear of
/// the damage another one found. This contract is frozen once released (ADR-0029).
/// </remarks>
public interface IWhiteListFlatFileDamageSource
{
    /// <summary>
    /// Raised when the store finds a stored day damaged. It is raised on the thread that found the damage, during the lookup, so a handler
    /// must return at once: queue the day and repair it elsewhere. An exception of a handler propagates to that lookup. Handlers must be
    /// thread-safe, since lookups run concurrently, and one damaged day can be reported several times (once per damaged part).
    /// </summary>
    event EventHandler<WhiteListFlatFileDayDamagedEventArgs>? DayDamaged;
}
