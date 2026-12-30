using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileMemoryStore"/>: both lists as sorted <see cref="WhiteListFlatFileHash"/> arrays on the managed
/// heap, each with a 16-bit prefix index (<see cref="PrefixIndex"/>, #541) built in the pass that reads it. A lookup reads the bucket of
/// the hash's prefix from the index and searches it by interpolation on the first eight bytes (<see cref="InterpolationSearch"/>), as
/// the disk store does.
/// </summary>
internal sealed class ArrayDayLookup(WhiteListFlatFileDayInfo info, WhiteListFlatFileHash[] active, int[] activeIndex, WhiteListFlatFileHash[] exempt,
    int[] exemptIndex) : DayLookup(info)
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
        return ReadAsync(day.Info, () => day.OpenActive(), () => day.OpenExempt(), cancellationToken);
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
        var activeIndex = new int[PrefixIndex.BoundsLength];
        var active = await ReadAllAsync(activeReader, info.ActiveCount, activeIndex, cancellationToken).ConfigureAwait(false);
        var exemptIndex = new int[PrefixIndex.BoundsLength];
        var exempt = await ReadAllAsync(exemptReader, info.ExemptCount, exemptIndex, cancellationToken).ConfigureAwait(false);
        return new ArrayDayLookup(info, active, activeIndex, exempt, exemptIndex);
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
        var found = list == WhiteListFlatFileList.Active ? Search(active, activeIndex, hash) : Search(exempt, exemptIndex, hash);
        return found ? Found : Missing;
    }

    // The whole list and its prefix index (PrefixIndex.WriteBounds), in one pass: each batch's prefixes are counted right after the
    // batch is read. A day's counts are at most FlatFileLimits.MaxListCount (2^26), so they fit an array.
    private static async Task<WhiteListFlatFileHash[]> ReadAllAsync(WhiteListFlatFileHashReader reader, long count, int[] index,
        CancellationToken cancellationToken)
    {
        var hashes = new WhiteListFlatFileHash[count];
        var position = 0;
        while (position < hashes.Length)
        {
            var read = await reader.ReadAsync(hashes.AsMemory(position, Math.Min(ReadBatch, hashes.Length - position)), cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException("The day's working file ended before its list.");
            PrefixIndex.Count(hashes.AsSpan(position, read), index);
            position += read;
        }

        PrefixIndex.WriteBounds(index, hashes.Length);
        return hashes;
    }

    // The bucket of the hash's prefix runs from its index entry to the next one (the last entry is the list's count). Interpolation on
    // the key (the first eight bytes), with the bucket's bounds, finds the first hash whose key isn't below the hash's; the hashes with
    // that key, which their other bytes tell apart, follow it.
    private static bool Search(WhiteListFlatFileHash[] hashes, int[] index, in WhiteListFlatFileHash hash)
    {
        var key = hash.Key;
        var prefix = PrefixIndex.Of(key);
        var start = index[prefix];
        var bucket = new ReadOnlySpan<WhiteListFlatFileHash>(hashes, start, index[prefix + 1] - start);
        var lowKey = MappedDayLookup.BucketLowKey(prefix);
        for (var i = InterpolationSearch.LowerBound(default(Keys), bucket, bucket.Length, lowKey, MappedDayLookup.BucketHighKey(lowKey), key);
            i < bucket.Length && bucket[i].Key == key;
            i++)
        {
            if (bucket[i].Equals(hash))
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
