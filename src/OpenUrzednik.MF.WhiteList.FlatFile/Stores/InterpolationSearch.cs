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
/// digest spreads evenly, then the caller's binary search over what is left. Both hot stores share it (ADR-0027). It ends and stays
/// inside the list for any data, even a list that isn't sorted (a mapped file can change on disk): every probe narrows the range by at
/// least the probe itself, and after <see cref="MaxProbes"/> probes the rest is the binary search's.
/// </summary>
internal static class InterpolationSearch
{
    /// <summary>A range this narrow or narrower is left to the caller's binary search: its few steps cost less than another probe.</summary>
    internal const int Window = 8;

    /// <summary>
    /// The most probes. Uniform keys need a few, but a skewed list (many keys close together, a few far apart) narrows the range by one
    /// hash per probe, so the search gives up and leaves the range to the binary search, which takes at most 26 steps for a list of
    /// 2^26 hashes (<c>FlatFileLimits.MaxListCount</c>).
    /// </summary>
    internal const int MaxProbes = 8;

    /// <summary>
    /// Narrows [0, <paramref name="count"/>) to the range that holds the hashes with <paramref name="key"/>, if the list has any: every
    /// hash before the range has a lower key, every hash from its end on a higher one. The caller searches the range for the whole hash;
    /// the range is empty when the key lies outside the bounds.
    /// </summary>
    /// <param name="keys">The layout of <paramref name="items"/>.</param>
    /// <param name="items">The list, sorted by its hashes' bytes, so by their keys.</param>
    /// <param name="count">The number of hashes of the list in <paramref name="items"/>.</param>
    /// <param name="lowKey">The lowest key the list can hold (its bucket's, or 0).</param>
    /// <param name="highKey">The highest key the list can hold.</param>
    /// <param name="key">The key of the hash searched.</param>
    /// <returns>The range: its first index and its end.</returns>
    internal static (int Low, int High) Narrow<TKeys, TItem>(TKeys keys, ReadOnlySpan<TItem> items, int count, ulong lowKey, ulong highKey, ulong key)
        where TKeys : struct, IHashKeys<TItem>
    {
        // A hash outside the bounds isn't in the list; the check also keeps highKey - lowKey from underflowing below.
        if (key < lowKey || key > highKey)
            return (0, 0);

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
            else if (stored > key)
            {
                high = position;
                highKey = stored;
            }
            else
            {
                // The probed hash has the key: the whole hashes decide from here, and the key may repeat on both sides.
                break;
            }
        }

        return (low, high);
    }
}
