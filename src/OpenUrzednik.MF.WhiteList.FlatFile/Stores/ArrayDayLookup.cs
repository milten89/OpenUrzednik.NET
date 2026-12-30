using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileMemoryStore"/>: both lists as sorted <see cref="WhiteListFlatFileHash"/> arrays on the managed
/// heap, each with a 16-bit prefix index (<see cref="PrefixIndex"/>, #541) built in the pass that reads it. A lookup reads the bucket of
/// the hash's prefix from the index and searches it by interpolation on the first eight bytes (<see cref="InterpolationSearch"/>), as
/// the disk store does.
/// </summary>
/// <remarks>
/// A day the refresher opened with damaged blocks (#553) keeps only the hashes outside them, still sorted, and for each run of damaged
/// hashes its place among them (<see cref="DamagedHashes"/>): a hash the arrays don't hold that would lie in such a place may be one of
/// the damaged hashes, so its lookup fails with the run's block instead of answering that the hash isn't there.
/// </remarks>
internal sealed class ArrayDayLookup(WhiteListFlatFileDayInfo info, WhiteListFlatFileHash[] active, int[] activeIndex, WhiteListFlatFileHash[] exempt,
    int[] exemptIndex, ArrayDayLookup.DamagedHashes? activeDamage = null, ArrayDayLookup.DamagedHashes? exemptDamage = null) : DayLookup(info)
{
    // Hashes read per call: 4 MB, so cancellation is checked between reads.
    private const int ReadBatch = 65_536;

    // Hashes a skip over damaged ones reads per call: one block's.
    private const int SkipBatch = BinaryDayFormat.BlockSize / WhiteListFlatFileHash.Size;

    /// <summary>
    /// Reads both lists of <paramref name="day"/> into arrays, the whole day before it is returned, without the hashes in its damaged
    /// blocks (<see cref="WhiteListFlatFileDay.DamagedBlocks"/>).
    /// </summary>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    /// <exception cref="IOException">The day's working file can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The day's working file can't be opened.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        return ReadAsync(day.Info, () => day.OpenActive(), () => day.OpenExempt(), day.ActiveDamage, day.ExemptDamage, cancellationToken);
    }

    /// <summary>
    /// Opens both readers, the active one first, and reads <paramref name="info"/>'s counts of hashes from them. When the exempt reader
    /// can't be opened, the active one is closed before the exception goes on.
    /// </summary>
    /// <exception cref="EndOfStreamException">A reader ended before its list's count.</exception>
    internal static Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, Func<WhiteListFlatFileHashReader> openActive,
        Func<WhiteListFlatFileHashReader> openExempt, CancellationToken cancellationToken)
        => ReadAsync(info, openActive, openExempt, Array.Empty<WhiteListFlatFileDay.DamagedRun>(), Array.Empty<WhiteListFlatFileDay.DamagedRun>(),
            cancellationToken);

    /// <summary>
    /// Opens both readers, the active one first, and reads <paramref name="info"/>'s counts of hashes from them, skipping the runs of
    /// damaged hashes of each list. When the exempt reader can't be opened, the active one is closed before the exception goes on.
    /// </summary>
    /// <exception cref="EndOfStreamException">A reader ended before its list's count.</exception>
    internal static async Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, Func<WhiteListFlatFileHashReader> openActive,
        Func<WhiteListFlatFileHashReader> openExempt, WhiteListFlatFileDay.DamagedRun[] activeRuns, WhiteListFlatFileDay.DamagedRun[] exemptRuns,
        CancellationToken cancellationToken)
    {
        using var activeReader = openActive();
        using var exemptReader = openExempt();
        var activeIndex = new int[PrefixIndex.BoundsLength];
        var active = await ReadAllAsync(activeReader, info.ActiveCount, activeRuns, activeIndex, cancellationToken).ConfigureAwait(false);
        var exemptIndex = new int[PrefixIndex.BoundsLength];
        var exempt = await ReadAllAsync(exemptReader, info.ExemptCount, exemptRuns, exemptIndex, cancellationToken).ConfigureAwait(false);
        return new ArrayDayLookup(info, active.Hashes, activeIndex, exempt.Hashes, exemptIndex, active.Damage, exempt.Damage);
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
        // Managed arrays: a block can't be damaged after the import, only the hashes the import left out (#553).
        return list == WhiteListFlatFileList.Active
            ? Contains(active, activeIndex, activeDamage, hash, out damagedOffset)
            : Contains(exempt, exemptIndex, exemptDamage, hash, out damagedOffset);
    }

    // Found, Missing, or BlockDamaged when the list left out damaged hashes where this one would lie.
    private static int Contains(WhiteListFlatFileHash[] hashes, int[] index, DamagedHashes? damage, in WhiteListFlatFileHash hash, out long damagedOffset)
    {
        damagedOffset = 0;
        if (Search(hashes, index, hash))
            return Found;

        // A list without damaged hashes, every list of a day checked in full, answers a miss without a second search.
        if (damage is null)
            return Missing;

        return damage.Covers(hashes, hash, out damagedOffset) ? BlockDamaged : Missing;
    }

    // The whole list but its damaged runs, and the prefix index of the hashes kept (PrefixIndex.WriteBounds), in one pass: each batch's
    // prefixes are counted right after the batch is read. A day's counts are at most FlatFileLimits.MaxListCount (2^26), so they fit an
    // array.
    private static async Task<(WhiteListFlatFileHash[] Hashes, DamagedHashes? Damage)> ReadAllAsync(WhiteListFlatFileHashReader reader, long count,
        WhiteListFlatFileDay.DamagedRun[] runs, int[] index, CancellationToken cancellationToken)
    {
        var damagedCount = 0L;
        foreach (var run in runs)
            damagedCount += run.Count;

        var hashes = new WhiteListFlatFileHash[count - damagedCount];
        var positions = Array.Empty<int>();
        var offsets = Array.Empty<long>();
        if (runs.Length != 0)
        {
            positions = new int[runs.Length];
            offsets = new long[runs.Length];
        }

        var position = 0;
        var skipped = 0L;
        for (var i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            var before = (int)(run.Start - skipped - position);
            await ReadIntoAsync(reader, hashes.AsMemory(position, before), index, cancellationToken).ConfigureAwait(false);
            position += before;
            await SkipAsync(reader, run.Count, cancellationToken).ConfigureAwait(false);
            skipped += run.Count;
            positions[i] = position;
            offsets[i] = run.Offset;
        }

        await ReadIntoAsync(reader, hashes.AsMemory(position), index, cancellationToken).ConfigureAwait(false);
        PrefixIndex.WriteBounds(index, hashes.Length);
        DamagedHashes? damage = null;
        if (runs.Length != 0)
            damage = new DamagedHashes(positions, offsets);
        return (hashes, damage);
    }

    // Fills `destination` from the reader in batches of ReadBatch, counting each batch's prefixes into `index`.
    private static async Task ReadIntoAsync(WhiteListFlatFileHashReader reader, Memory<WhiteListFlatFileHash> destination, int[] index,
        CancellationToken cancellationToken)
    {
        while (destination.Length != 0)
        {
            var batch = destination.Slice(0, Math.Min(ReadBatch, destination.Length));
            await FillAsync(reader, batch, cancellationToken).ConfigureAwait(false);
            PrefixIndex.Count(batch.Span, index);
            destination = destination.Slice(batch.Length);
        }
    }

    // Reads `count` hashes and drops them.
    private static async Task SkipAsync(WhiteListFlatFileHashReader reader, long count, CancellationToken cancellationToken)
    {
        var dropped = new WhiteListFlatFileHash[SkipBatch];
        var remaining = count;
        while (remaining != 0)
        {
            var length = (int)Math.Min(SkipBatch, remaining);
            await FillAsync(reader, dropped.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            remaining -= length;
        }
    }

    // Fills `destination` from the reader, which may return fewer hashes per read.
    private static async Task FillAsync(WhiteListFlatFileHashReader reader, Memory<WhiteListFlatFileHash> destination, CancellationToken cancellationToken)
    {
        while (destination.Length != 0)
        {
            var read = await reader.ReadAsync(destination, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException("The day's working file ended before its list.");
            destination = destination.Slice(read);
        }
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

    /// <summary>
    /// Where a list left out runs of damaged hashes (#553): for each run, the position in the kept array that the run's hashes would take,
    /// and the offset of its first damaged block. Two runs never share a position: hashes outside the damaged blocks lie between them.
    /// </summary>
    internal sealed class DamagedHashes(int[] positions, long[] offsets)
    {
        /// <summary>
        /// Whether <paramref name="hash"/>, which <paramref name="hashes"/> doesn't hold, lies where a run was left out, strictly between the
        /// kept hashes around it (or before the first, or after the last); then <paramref name="offset"/> is the run's first block.
        /// </summary>
        internal bool Covers(WhiteListFlatFileHash[] hashes, in WhiteListFlatFileHash hash, out long offset)
        {
            // The complement of the position the missing hash would take among the kept ones.
            offset = 0;
            var position = ~Array.BinarySearch(hashes, hash);
            var run = Array.BinarySearch(positions, position);
            if (run < 0)
                return false;

            offset = offsets[run];
            return true;
        }
    }

    // The keys of an array of hashes: each hash's first eight bytes are a field of the struct.
    private readonly struct Keys : IHashKeys<WhiteListFlatFileHash>
    {
        public ulong KeyAt(ReadOnlySpan<WhiteListFlatFileHash> items, int index) => items[index].Key;
    }
}
