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

    /// <summary>The day's info, as the store keeps it.</summary>
    internal WhiteListFlatFileDayInfo Info { get; } = info;

    /// <summary>
    /// Looks the candidates up in their order, each in the active list first, then in the exempt list: the lowest candidate either
    /// list holds wins.
    /// </summary>
    /// <returns>The match, or a <see cref="WhiteListFlatFileHeaderInvalidError"/> (<c>activeIndex</c>, <c>exemptIndex</c>) when a
    /// list's index doesn't fit it.</returns>
    internal OpenUrzednikResult<WhiteListFlatFileMatch> Find(IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Count; i++)
        {
            var hash = hashes[i];
            var active = Contains(WhiteListFlatFileList.Active, hash);
            if (active == Found)
                return new(WhiteListFlatFileMatch.Active(i));
            if (active == Damaged)
                return IndexDamaged("activeIndex");

            var exempt = Contains(WhiteListFlatFileList.Exempt, hash);
            if (exempt == Found)
                return new(WhiteListFlatFileMatch.Exempt(i));
            if (exempt == Damaged)
                return IndexDamaged("exemptIndex");
        }

        return new(WhiteListFlatFileMatch.None);
    }

    /// <summary>Releases what the day holds (a mapping); a lookup must not run after it.</summary>
    public abstract void Dispose();

    /// <summary>Whether <paramref name="list"/> holds <paramref name="hash"/>: <see cref="Found"/>, <see cref="Missing"/> or <see cref="Damaged"/>.</summary>
    protected abstract int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash);

    private static OpenUrzednikResult<WhiteListFlatFileMatch> IndexDamaged(string field)
        => new(new WhiteListFlatFileHeaderInvalidError("A list's prefix index in the hot store doesn't fit the list.", field));
}
