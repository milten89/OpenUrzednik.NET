using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/> while it is mapped: reference-counted, so a lookup that holds it finishes on the
/// mapping even when the day is deleted or replaced meanwhile (ADR-0027). The store holds one reference until it retires the lease;
/// the last <see cref="Release"/> unmaps the day.
/// </summary>
internal sealed class DayLease(DayLookup lookup, string path, long fileLength, DateTime lastWriteTimeUtc)
{
    // The store's own reference, until Retire.
    private int _references = 1;
    private int _retired;
    private int _damagedIndexReported;

    /// <summary>The mapped day.</summary>
    internal DayLookup Lookup { get; } = lookup;

    /// <summary>
    /// The path of the day's file, where the store checks on each <c>GetDayAsync</c> that the file is still the one this lease maps,
    /// without building the path again (#630).
    /// </summary>
    internal string Path { get; } = path;

    /// <summary>Whether the file at the day's path is still the one this lease maps: the same length and last write time.</summary>
    internal bool Maps(FileInfo file) => file.Length == fileLength && file.LastWriteTimeUtc == lastWriteTimeUtc;

    /// <summary>
    /// Whether this is the first call, so the store logs a prefix index that doesn't fit its list once per mapped file, however many
    /// lookups find it (#560).
    /// </summary>
    internal bool TryReportDamagedIndex() => Interlocked.Exchange(ref _damagedIndexReported, 1) == 0;

    /// <summary>Takes a reference for a lookup, unless the store retired the lease (the day was deleted or replaced).</summary>
    /// <returns><see langword="false"/> when the lease is retired: open the day again.</returns>
    internal bool TryAcquire()
    {
        while (true)
        {
            var references = Volatile.Read(ref _references);
            if (references == 0 || Volatile.Read(ref _retired) != 0)
                return false;
            if (Interlocked.CompareExchange(ref _references, references + 1, references) == references)
                return true;
        }
    }

    /// <summary>Gives a reference back; the last one unmaps the day.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The lease owns the lookup passed to its constructor: the last reference unmaps it.")]
    internal void Release()
    {
        if (Interlocked.Decrement(ref _references) == 0)
            Lookup.Dispose();
    }

    /// <summary>Gives the store's own reference back, once: the day is unmapped when the lookups holding it finish.</summary>
    internal void Retire()
    {
        if (Interlocked.Exchange(ref _retired, 1) == 0)
            Release();
    }
}
