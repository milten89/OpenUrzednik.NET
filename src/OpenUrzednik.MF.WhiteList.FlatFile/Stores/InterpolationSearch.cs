namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// How a list of hashes gives its keys to <see cref="InterpolationSearch"/>: the first eight bytes of the hash at an index, as a
/// big-endian number. A stateless struct per layout (the memory store's array, the mapped file's bytes), so the search compiles to
/// direct reads, with no delegate and no boxing.
/// </summary>
/// <typeparam name="TItem">The element of the span the list sits in.</typeparam>
internal interface IHashKeys<TItem>
{
    /// <summary>The key of the hash at <paramref name="index"/> of <paramref name="items"/>.</summary>
    ulong KeyAt(ReadOnlySpan<TItem> items, int index);
}

/// <summary>
/// The search of the flat file's lookups inside a sorted list of hashes (#481): interpolation on the hash's first eight bytes, which a
/// digest spreads evenly, then a binary search that halves what is left to a window and a scan of the window, all on the keys alone.
/// Both hot stores share it (ADR-0027). It ends and stays inside the list for any data, even a list that isn't sorted (a mapped file can
/// change on disk): every probe narrows the range by at least the probe itself, and after <see cref="MaxProbes"/> probes the rest is the
/// binary search's and the scan's.
/// </summary>
internal static class InterpolationSearch
{
    /// <summary>
    /// A range this narrow or narrower is scanned: reading its neighbouring hashes in order costs less than another interpolation or
    /// halving.
    /// </summary>
    internal const int Window = 8;

    /// <summary>
    /// The most interpolation probes. Uniform keys need a few, but a skewed list (many keys close together, a few far apart) narrows the
    /// range by one hash per probe, so the search gives up and leaves the range to the binary search, which takes at most 26 steps for a
    /// list of 2^26 hashes (<c>FlatFileLimits.MaxListCount</c>).
    /// </summary>
    internal const int MaxProbes = 8;

    /// <summary>
    /// The first index of the list whose key isn't below <paramref name="key"/>: <paramref name="count"/> when every key is below it.
    /// The caller looks at the hashes from there on while their key is <paramref name="key"/>, which the other bytes tell apart.
    /// </summary>
    /// <param name="keys">The layout of <paramref name="items"/>.</param>
    /// <param name="items">The list, sorted by its hashes' bytes, so by their keys.</param>
    /// <param name="count">The number of hashes of the list in <paramref name="items"/>.</param>
    /// <param name="lowKey">The lowest key the list can hold (its bucket's, or 0).</param>
    /// <param name="highKey">The highest key the list can hold.</param>
    /// <param name="key">The key of the hash searched.</param>
    internal static int LowerBound<TKeys, TItem>(TKeys keys, ReadOnlySpan<TItem> items, int count, ulong lowKey, ulong highKey, ulong key)
        where TKeys : struct, IHashKeys<TItem>
    {
        // A key outside the bounds is below every key of the list or above all of them; this also keeps highKey - lowKey from
        // underflowing below.
        if (key < lowKey)
            return 0;
        if (key > highKey)
            return count;

        // The answer lies in [low, high]: every hash before low has a lower key, and the hash at high, if any, a key that isn't lower.
        var low = 0;
        var high = count;
        for (var probes = 0; high - low > Window && probes < MaxProbes; probes++)
        {
            // The key's place between the bounds, as a fraction of the range: with lowKey <= key <= highKey it is in [0, 1], and
            // rounding can make it 1. The clamps keep the probe inside [low, high) whatever the arithmetic gives.
            var fraction = (key - lowKey) / ((double)(highKey - lowKey) + 1);
            var position = Math.Max(low, Math.Min(low + (int)(fraction * (high - low)), high - 1));
            var stored = keys.KeyAt(items, position);
            if (stored < key)
            {
                low = position + 1;
                lowKey = stored;
            }
            else
            {
                high = position;
                highKey = stored;
            }
        }

        // A range the probes left wide (they gave up) is halved to a window; the window is then scanned for the first key not below
        // the key, which reads the neighbouring hashes in order.
        while (high - low > Window)
        {
            // A list holds at most 2^26 hashes, so the sum doesn't overflow.
            var middle = (int)((uint)(low + high) / 2);
            if (keys.KeyAt(items, middle) < key)
                low = middle + 1;
            else
                high = middle;
        }

        while (low != high && keys.KeyAt(items, low) < key)
            low++;

        return low;
    }
}
