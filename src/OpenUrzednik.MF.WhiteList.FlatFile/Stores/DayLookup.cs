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

    // The completed tasks of the common answers (#547), filled on first use: the slot of candidate i in list l is i * Lists + l. Filled
    // here rather than built in a static initializer, whose mutants Stryker's shared test host never activates (ADR-0028).
    private static readonly Task<OpenUrzednikResult<WhiteListFlatFileMatch>>?[] CompletedFinds =
        new Task<OpenUrzednikResult<WhiteListFlatFileMatch>>?[CachedCandidates * Lists];

    /// <summary>The day's info, as the store keeps it.</summary>
    internal WhiteListFlatFileDayInfo Info { get; } = info;

    /// <summary>
    /// The completed task of a lookup's answer, as a store's <c>FindAsync</c> returns it once the answer is known: a shared one for
    /// <see cref="WhiteListFlatFileMatch.None"/> and for a match of one of the first <see cref="CachedCandidates"/> candidates, so the
    /// usual answer allocates nothing (#547); a new one for a failure or a later candidate.
    /// </summary>
    internal static Task<OpenUrzednikResult<WhiteListFlatFileMatch>> Completed(in OpenUrzednikResult<WhiteListFlatFileMatch> found)
    {
        if (found.IsFailure)
            return Task.FromResult(found);

        var match = found.Value;
        if (match.CandidateIndex >= CachedCandidates)
            return Task.FromResult(found);

        // Two lookups that fill a slot at once each store an equal completed task, and either answers; a reference is written whole, and
        // .NET publishes an object's fields before a reference to it.
        return CompletedFinds[(match.CandidateIndex * Lists) + (int)match.List] ??= Task.FromResult(found);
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
        // The callers pass arrays (the verifier's candidates): a span reads them without an interface call per candidate (#547).
        var array = hashes as WhiteListFlatFileHash[];
        if (array is not null)
            return Find(array.AsSpan());

        for (var i = 0; i < hashes.Count; i++)
        {
            if (TryMatch(hashes[i], i, out var found))
                return found;
        }

        return new(WhiteListFlatFileMatch.None);
    }

    /// <summary>Releases what the day holds (a mapping); a lookup must not run after it.</summary>
    public abstract void Dispose();

    /// <summary>
    /// Whether <paramref name="list"/> holds <paramref name="hash"/>: <see cref="Found"/>, <see cref="Missing"/>, <see cref="Damaged"/>
    /// or <see cref="BlockDamaged"/>, with the damaged block's offset in <paramref name="damagedOffset"/> (else any value).
    /// </summary>
    protected abstract int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset);

    private OpenUrzednikResult<WhiteListFlatFileMatch> Find(ReadOnlySpan<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Length; i++)
        {
            if (TryMatch(in hashes[i], i, out var found))
                return found;
        }

        return new(WhiteListFlatFileMatch.None);
    }

    // Candidate `candidate`, in the active list first, then in the exempt list: true with the match or the failure in `found`, false when
    // neither list holds it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryMatch(in WhiteListFlatFileHash hash, int candidate, out OpenUrzednikResult<WhiteListFlatFileMatch> found)
    {
        var active = Contains(WhiteListFlatFileList.Active, hash, out var damagedOffset);
        if (active == Found)
        {
            found = new(WhiteListFlatFileMatch.Active(candidate));
            return true;
        }

        if (active != Missing)
        {
            found = Failed(active, "activeIndex", damagedOffset);
            return true;
        }

        var exempt = Contains(WhiteListFlatFileList.Exempt, hash, out damagedOffset);
        if (exempt == Found)
        {
            found = new(WhiteListFlatFileMatch.Exempt(candidate));
            return true;
        }

        if (exempt == Missing)
        {
            found = default;
            return false;
        }

        found = Failed(exempt, "exemptIndex", damagedOffset);
        return true;
    }

    // A damaged index (the list's field), or a damaged block (its offset).
    private static OpenUrzednikResult<WhiteListFlatFileMatch> Failed(int outcome, string field, long damagedOffset)
        => new(outcome == Damaged
            ? new WhiteListFlatFileHeaderInvalidError("A list's prefix index in the hot store doesn't fit the list.", field)
            : new WhiteListFlatFileBlockDamagedError(
                "A block of the hot store's day file doesn't match its checksum: the day file is partially damaged, and lookups that don't read this block still work.",
                damagedOffset));
}
