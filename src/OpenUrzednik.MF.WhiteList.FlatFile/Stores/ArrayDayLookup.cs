namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileMemoryStore"/>: both lists as sorted <see cref="WhiteListFlatFileHash"/> arrays on the managed
/// heap, searched by binary search.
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
    internal static Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, Func<WhiteListFlatFileHashReader> openActive,
        Func<WhiteListFlatFileHashReader> openExempt, CancellationToken cancellationToken)
    {
        var activeReader = openActive();
        WhiteListFlatFileHashReader? exemptReader = null;
        try
        {
            exemptReader = openExempt();
        }
        finally
        {
            if (exemptReader is null)
                activeReader.Dispose();
        }

        return ReadAsync(info, activeReader, exemptReader, cancellationToken);
    }

    /// <summary>Reads <paramref name="info"/>'s counts of hashes from the two readers, which it disposes.</summary>
    /// <exception cref="EndOfStreamException">A reader ended before its list's count.</exception>
    internal static async Task<ArrayDayLookup> ReadAsync(WhiteListFlatFileDayInfo info, WhiteListFlatFileHashReader activeReader,
        WhiteListFlatFileHashReader exemptReader, CancellationToken cancellationToken)
    {
        using (activeReader)
        using (exemptReader)
        {
            var active = await ReadAllAsync(activeReader, info.ActiveCount, cancellationToken).ConfigureAwait(false);
            var exempt = await ReadAllAsync(exemptReader, info.ExemptCount, cancellationToken).ConfigureAwait(false);
            return new ArrayDayLookup(info, active, exempt);
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        // Managed memory only: the garbage collector takes the arrays.
    }

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash)
        => BinarySearch(list == WhiteListFlatFileList.Active ? active : exempt, hash) ? Found : Missing;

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

    // The struct's own comparison (eight integers), without the generic comparer of Array.BinarySearch. A lower-bound search (the first
    // hash not below `hash`), then one comparison: no branch on equality inside the loop, so no comparison has an equivalent mutant
    // (ADR-0028). A list holds at most 2^26 hashes, so the sum doesn't overflow.
    private static bool BinarySearch(WhiteListFlatFileHash[] hashes, in WhiteListFlatFileHash hash)
    {
        var low = 0;
        var high = hashes.Length;
        while (low != high)
        {
            var middle = (int)((uint)(low + high) / 2);
            if (hashes[middle].CompareTo(hash) < 0)
                low = middle + 1;
            else
                high = middle;
        }

        return low != hashes.Length && hashes[low].Equals(hash);
    }
}
