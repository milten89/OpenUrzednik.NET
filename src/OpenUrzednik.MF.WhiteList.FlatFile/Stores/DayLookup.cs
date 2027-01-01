using System.Runtime.CompilerServices;

using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The read path of one day in a built-in hot store (ADR-0027): the day's info and the lookup of a list of candidates. Each store keeps
/// its days in its own form (a day file, mapped or read with file reads: <see cref="FileDayLookup"/>; managed arrays).
/// </summary>
internal abstract class DayLookup(WhiteListFlatFileDayInfo info) : IDisposable
{
    /// <summary><see cref="Contains"/>: the hash is in the list.</summary>
    protected const int Found = 1;

    /// <summary><see cref="Contains"/>: the hash isn't in the list.</summary>
    protected const int Missing = 0;

    /// <summary><see cref="Contains"/>: the list's prefix index doesn't fit the list, so the day can't be searched.</summary>
    protected const int Damaged = -1;

    /// <summary><see cref="Contains"/>: a block the lookup reads doesn't match its checksum (#506), so this lookup can't be answered.</summary>
    protected const int BlockDamaged = -2;

    /// <summary>The candidates whose matches <see cref="Completed"/> keeps a completed task for, in each list.</summary>
    internal const int CachedCandidates = 32;

    // One slot per list (WhiteListFlatFileList: None 0, Active 1, Exempt 2) for each cached candidate.
    private const int Lists = 3;

    // The completed tasks of the day's usual answers (#547), filled on first use: the slot of candidate i in list l is i * Lists + l. One
    // table per day, not a static one: Stryker's test host keeps static state between mutants, so a static table filled once would hide
    // the mutants of its filling (/stryker section 4, item 5).
    private readonly Task<OpenUrzednikResult<WhiteListFlatFileMatch>>?[] _completed =
        new Task<OpenUrzednikResult<WhiteListFlatFileMatch>>?[CachedCandidates * Lists];

    /// <summary>The day's info, as the store keeps it.</summary>
    internal WhiteListFlatFileDayInfo Info { get; } = info;

    /// <summary>
    /// The completed task of <see cref="Info"/>, as a store's <c>GetDayAsync</c> returns it for this stored day: one for the day's every
    /// call, so a call allocates no task (#631). It goes with this object, so a day that takes this one's place answers with its own. It
    /// doesn't use the day's file, so it may be read after the call's lease is given back.
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> CompletedInfo { get; } = Task.FromResult(OpenUrzednikResult.Success(info));

    /// <summary>
    /// The completed task of an answer of this day's lookup, as a store's <c>FindAsync</c> returns it once the answer is known: one the
    /// day's lookups share for <see cref="WhiteListFlatFileMatch.None"/> and for a match of one of the first
    /// <see cref="CachedCandidates"/> candidates, so the usual answer allocates no task (#547); a new one for a failure or a later
    /// candidate. It doesn't use the day's file, so it may run after the lookup's lease is given back.
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileMatch>> Completed(in OpenUrzednikResult<WhiteListFlatFileMatch> found)
    {
        if (found.IsFailure)
            return Task.FromResult(found);

        var match = found.Value;
        if (match.CandidateIndex >= CachedCandidates)
            return Task.FromResult(found);

        // A plain read of the slot, and a ref to it only for the write, which would type-check the array's covariance on every call. The
        // volatile write publishes the whole task to the lookups that read the slot; two lookups that fill it at once each store an equal
        // completed task, and either answers.
        var index = (match.CandidateIndex * Lists) + (int)match.List;
        var task = _completed[index];
        if (task is null)
        {
            task = Task.FromResult(found);
            Volatile.Write(ref _completed[index], task);
        }

        return task;
    }

    /// <summary>
    /// Looks the candidates up in their order, each in the active list first, then in the exempt list: the lowest candidate either
    /// list holds wins.
    /// </summary>
    /// <returns>The match, or a <see cref="WhiteListFlatFileHeaderInvalidError"/> (<c>activeIndex</c>, <c>exemptIndex</c>) when a
    /// list's index doesn't fit it, or a <see cref="WhiteListFlatFileBlockDamagedError"/> when a block it reads doesn't match its
    /// checksum.</returns>
    internal OpenUrzednikResult<WhiteListFlatFileMatch> Find(IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        // The verifier passes arrays: a span reads them without the interface's calls per candidate (#547). Any other list goes through
        // the interface.
        var array = hashes as WhiteListFlatFileHash[];
        if (array is not null)
            return Find(array.AsSpan());

        return FindInList(hashes);
    }

    /// <summary>Releases what the day holds (a mapping); a lookup must not run after it.</summary>
    public abstract void Dispose();

    /// <summary>
    /// Whether <paramref name="list"/> holds <paramref name="hash"/>: <see cref="Found"/>, <see cref="Missing"/>, <see cref="Damaged"/>
    /// or <see cref="BlockDamaged"/>, with the damaged block's offset in <paramref name="damagedOffset"/> (else any value).
    /// </summary>
    protected abstract int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset);

    // The loops are kept out of the callers, so each store's FindAsync stays small: with them inlined it was one method of the whole
    // lookup, where the .NET 10 JIT's inlining budget ran out and left calls on the exempt list's path, and exempt hits were slower. Each
    // loop inlines Match, so a candidate makes no call to Match, only its Contains calls: with a call per candidate, the memory store's
    // 24-candidate batch was slower.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private OpenUrzednikResult<WhiteListFlatFileMatch> Find(ReadOnlySpan<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Length; i++)
        {
            var found = Match(in hashes[i], i);
            if (IsAnswer(found))
                return found;
        }

        return new(WhiteListFlatFileMatch.None);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private OpenUrzednikResult<WhiteListFlatFileMatch> FindInList(IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Count; i++)
        {
            var found = Match(hashes[i], i);
            if (IsAnswer(found))
                return found;
        }

        return new(WhiteListFlatFileMatch.None);
    }

    // Whether Match's result ends the lookup: a match or a failure; None means neither list holds the candidate.
    private static bool IsAnswer(in OpenUrzednikResult<WhiteListFlatFileMatch> found)
        => found.IsFailure || found.Value.List != WhiteListFlatFileList.None;

    // Candidate `candidate`, in the active list first, then in the exempt list: the match, a failure, or None when neither list holds it.
    // It returns its result: an out parameter took a write barrier for each store of the result's errors reference.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private OpenUrzednikResult<WhiteListFlatFileMatch> Match(in WhiteListFlatFileHash hash, int candidate)
    {
        var active = Contains(WhiteListFlatFileList.Active, hash, out var damagedOffset);
        if (active == Found)
            return new(WhiteListFlatFileMatch.Active(candidate));
        if (active != Missing)
            return Failed(active, "activeIndex", damagedOffset);

        var exempt = Contains(WhiteListFlatFileList.Exempt, hash, out damagedOffset);
        if (exempt == Found)
            return new(WhiteListFlatFileMatch.Exempt(candidate));

        return exempt == Missing ? new(WhiteListFlatFileMatch.None) : Failed(exempt, "exemptIndex", damagedOffset);
    }

    // A damaged index (the list's field), or a damaged block (its offset).
    private static OpenUrzednikResult<WhiteListFlatFileMatch> Failed(int outcome, string field, long damagedOffset)
        => new(outcome == Damaged
            ? new WhiteListFlatFileHeaderInvalidError("A list's prefix index in the hot store doesn't fit the list.", field)
            : BlockDamagedError(damagedOffset));

    /// <summary>The error of a lookup that reads a damaged block, and of the store's report of the block (#554).</summary>
    /// <param name="offset">The block's offset in the file.</param>
    internal static WhiteListFlatFileBlockDamagedError BlockDamagedError(long offset)
        => new("A block of the hot store's day file doesn't match its checksum: the day file is partially damaged, and lookups that don't read this block still work.",
            offset);
}
