using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The read path of one day in a built-in hot store (ADR-0027): the day's info and the lookup of a list of candidates. Each store keeps
/// its days in its own form (a mapped day file, managed arrays); another read method (#480's file reads) is one more subclass.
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

    /// <summary>The day's info, as the store keeps it.</summary>
    internal WhiteListFlatFileDayInfo Info { get; } = info;

    /// <summary>
    /// Looks the candidates up in their order, each in the active list first, then in the exempt list: the lowest candidate either
    /// list holds wins.
    /// </summary>
    /// <returns>The match, or a <see cref="WhiteListFlatFileHeaderInvalidError"/> (<c>activeIndex</c>, <c>exemptIndex</c>) when a
    /// list's index doesn't fit it, or a <see cref="WhiteListFlatFileBlockDamagedError"/> when a block it reads doesn't match its
    /// checksum.</returns>
    internal OpenUrzednikResult<WhiteListFlatFileMatch> Find(IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Count; i++)
        {
            var hash = hashes[i];
            var active = Contains(WhiteListFlatFileList.Active, hash, out var damagedOffset);
            if (active == Found)
                return new(WhiteListFlatFileMatch.Active(i));
            if (active != Missing)
                return Failed(active, "activeIndex", damagedOffset);

            var exempt = Contains(WhiteListFlatFileList.Exempt, hash, out damagedOffset);
            if (exempt == Found)
                return new(WhiteListFlatFileMatch.Exempt(i));
            if (exempt != Missing)
                return Failed(exempt, "exemptIndex", damagedOffset);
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

    // A damaged index (the list's field), or a damaged block (its offset).
    private static OpenUrzednikResult<WhiteListFlatFileMatch> Failed(int outcome, string field, long damagedOffset)
        => new(outcome == Damaged
            ? new WhiteListFlatFileHeaderInvalidError("A list's prefix index in the hot store doesn't fit the list.", field)
            : new WhiteListFlatFileBlockDamagedError(
                "A block of the hot store's day file doesn't match its checksum: the day file is partially damaged, and lookups that don't read this block still work.",
                damagedOffset));
}
