namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// How a prefix index holds its entries: the binary day file's little-endian <see cref="uint"/> bytes, the memory store's
/// <see cref="int"/> array. A stateless struct per layout, so <see cref="PrefixIndex.Write"/> compiles to direct writes, with no delegate
/// and no boxing.
/// </summary>
/// <typeparam name="TItem">The element of the span the index sits in.</typeparam>
internal interface IPrefixIndexEntries<TItem>
{
    /// <summary>Writes the entry of <paramref name="prefix"/>: <paramref name="start"/>, the position of its bucket's first hash.</summary>
    void Write(Span<TItem> index, int prefix, int start);
}

/// <summary>
/// The 16-bit prefix index of a sorted list of hashes (ADR-0027): for each prefix (a hash's first two bytes, big-endian), the position
/// of the first hash with that prefix or a greater one, so a prefix's bucket runs from its entry to the next. The binary day file
/// writes and checks one per list (<see cref="SortedHashScanner"/>), and the memory store builds one per list when it loads a day
/// (#541); both build it from the counts of each prefix with <see cref="Write"/>.
/// </summary>
internal static class PrefixIndex
{
    /// <summary>The bits of a key (a hash's first eight bytes, big-endian) after its 16-bit prefix.</summary>
    internal const int KeyBitsAfterPrefix = 48;

    /// <summary>
    /// The entries of the memory store's index of a list (<see cref="WriteBounds"/>): one per prefix, then the list's count, so the last
    /// bucket ends at an entry too.
    /// </summary>
    internal const int BoundsLength = BinaryDayFormat.IndexEntries + 1;

    /// <summary>The prefix of <paramref name="key"/>: its first two bytes.</summary>
    // An unsigned shift of the key as a long: inline shift code on every target (a ulong division is a helper call on 32-bit
    // runtimes), and no equivalent mutant (ADR-0028): a shift of the ulong itself makes `>>` and `>>>` the same, while on a long
    // Stryker's `>>>` to `>>` sign-extends the keys from 2^63 up.
    internal static int Of(ulong key) => (int)((long)key >>> KeyBitsAfterPrefix);

    /// <summary>Adds the prefixes of <paramref name="hashes"/> to <paramref name="counts"/>, one count per prefix.</summary>
    internal static void Count(ReadOnlySpan<WhiteListFlatFileHash> hashes, Span<int> counts)
    {
        foreach (ref readonly var hash in hashes)
            counts[Of(hash.Key)]++;
    }

    /// <summary>
    /// Writes the index of a list from the counts of its prefixes: entry p is the sum of the counts below p. Each count is read before
    /// its entry is written, so <paramref name="counts"/> and <paramref name="index"/> may be the same memory (<see cref="WriteBounds"/>).
    /// </summary>
    /// <param name="entries">The layout of <paramref name="index"/>.</param>
    /// <param name="counts">The number of hashes with each prefix; at least <see cref="BinaryDayFormat.IndexEntries"/> of them.</param>
    /// <param name="index">Room for <see cref="BinaryDayFormat.IndexEntries"/> entries.</param>
    internal static void Write<TEntries, TItem>(TEntries entries, ReadOnlySpan<int> counts, Span<TItem> index)
        where TEntries : struct, IPrefixIndexEntries<TItem>
    {
        // A list holds at most 2^26 hashes (FlatFileLimits.MaxListCount), so the sum doesn't overflow.
        var start = 0;
        for (var prefix = 0; prefix < BinaryDayFormat.IndexEntries; prefix++)
        {
            var count = counts[prefix];
            entries.Write(index, prefix, start);
            start += count;
        }
    }

    /// <summary>
    /// Turns the counts of a list's prefixes (<see cref="Count"/>) into the memory store's index of it, in place: entry p for
    /// p &lt; 65,536 is the position of the bucket of p, and the last entry is <paramref name="count"/>, the end of the last bucket.
    /// </summary>
    /// <param name="countsThenBounds">The counts of the list's prefixes, <see cref="BoundsLength"/> entries long.</param>
    /// <param name="count">The list's number of hashes.</param>
    internal static void WriteBounds(int[] countsThenBounds, int count)
    {
        Write(default(BoundEntries), countsThenBounds, countsThenBounds.AsSpan());
        countsThenBounds[BinaryDayFormat.IndexEntries] = count;
    }

    // The memory store's entries: one int per prefix.
    private readonly struct BoundEntries : IPrefixIndexEntries<int>
    {
        public void Write(Span<int> index, int prefix, int start) => index[prefix] = start;
    }
}
