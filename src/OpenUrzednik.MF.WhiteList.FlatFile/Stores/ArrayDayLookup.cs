namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileMemoryStore"/>: both lists as sorted <see cref="WhiteListFlatFileHash"/> arrays on the managed
/// heap, searched by interpolation on the first eight bytes (<see cref="InterpolationSearch"/>), then by binary search.
/// </summary>
internal sealed class ArrayDayLookup(WhiteListFlatFileDayInfo info, WhiteListFlatFileHash[] active, WhiteListFlatFileHash[] exempt) : DayLookup(info)
{
    // Hashes read per call: 4 MB, so cancellation is checked between reads.
    private const int ReadBatch = 65_536;

    /// <summary>Reads both lists of <paramref name="day"/> into arrays, the whole day before it is returned.</summary>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    /// <exception cref="IOException">The day's working file can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The day's working file can't be opened.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        var info = new WhiteListFlatFileDayInfo(day.Date, day.TransformationCount, day.Masks, day.ActiveCount, day.ExemptCount);
        return ReadAsync(info, () => day.OpenActive(), () => day.OpenExempt(), cancellationToken);
    }

    /// <summary>
    /// Opens both readers, the active one first, and reads <paramref name="info"/>'s counts of hashes from them. When the exempt reader
    /// can't be opened, the active one is closed before the exception goes on.
    /// </summary>
    /// <exception cref="EndOfStreamException">A reader ended before its list's count.</exception>
    internal static async Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, Func<WhiteListFlatFileHashReader> openActive,
        Func<WhiteListFlatFileHashReader> openExempt, CancellationToken cancellationToken)
    {
        using var activeReader = openActive();
        using var exemptReader = openExempt();
        var active = await ReadAllAsync(activeReader, info.ActiveCount, cancellationToken).ConfigureAwait(false);
        var exempt = await ReadAllAsync(exemptReader, info.ExemptCount, cancellationToken).ConfigureAwait(false);
        return new ArrayDayLookup(info, active, exempt);
    }

    /// <summary>Reads <paramref name="info"/>'s counts of hashes from the two readers, which it disposes.</summary>
    /// <exception cref="EndOfStreamException">A reader ended before its list's count.</exception>
    internal static Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, WhiteListFlatFileHashReader activeReader,
        WhiteListFlatFileHashReader exemptReader, CancellationToken cancellationToken)
        => ReadAsync(info, () => activeReader, () => exemptReader, cancellationToken);

    /// <inheritdoc />
    public override void Dispose()
    {
        // Managed memory only: the garbage collector takes the arrays.
    }

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset)
    {
        // Managed arrays read from a checked day: no block can be damaged.
        damagedOffset = 0;
        return Search(list == WhiteListFlatFileList.Active ? active : exempt, hash) ? Found : Missing;
    }

    // The whole list; a day's counts are at most FlatFileLimits.MaxListCount (2^26), so they fit an array.
    private static async Task<WhiteListFlatFileHash[]> ReadAllAsync(WhiteListFlatFileHashReader reader, long count, CancellationToken cancellationToken)
    {
        var hashes = new WhiteListFlatFileHash[count];
        var position = 0;
        while (position < hashes.Length)
        {
            var read = await reader.ReadAsync(hashes.AsMemory(position, Math.Min(ReadBatch, hashes.Length - position)), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException("The day's working file ended before its list.");
            position += read;
        }

        return hashes;
    }

    // Interpolation on the key (the first eight bytes) finds the first hash whose key isn't below the hash's, with bounds of the whole
    // range of a ulong: the list has no prefix index. The hashes with that key, which their other bytes tell apart, follow it.
    private static bool Search(WhiteListFlatFileHash[] hashes, in WhiteListFlatFileHash hash)
    {
        var key = hash.Key;
        for (var i = InterpolationSearch.LowerBound(default(Keys), hashes, hashes.Length, ulong.MinValue, ulong.MaxValue, key);
            i < hashes.Length && hashes[i].Key == key;
            i++)
        {
            if (hashes[i].Equals(hash))
                return true;
        }

        return false;
    }

    // The keys of an array of hashes: each hash's first eight bytes are a field of the struct.
    private readonly struct Keys : IHashKeys<WhiteListFlatFileHash>
    {
        public ulong KeyAt(ReadOnlySpan<WhiteListFlatFileHash> items, int index) => items[index].Key;
    }
}
