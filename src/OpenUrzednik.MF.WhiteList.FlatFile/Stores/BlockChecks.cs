using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The blocks a day's lookups checked (#506): one bit per block that matched its table entry, and one per block that didn't, so the
/// store hears of each damaged block once. Bits are only ever set, each with a compare-and-swap on its 64-bit word, and read with a
/// volatile load: a lookup that misses a bit set meanwhile checks the block once more, never less. Both read methods
/// (<see cref="MappedDayLookup"/>, <see cref="RandomAccessDayLookup"/>) check their blocks here.
/// </summary>
/// <param name="layout">The day file's layout, which tells how many blocks it has and where its table is.</param>
internal sealed class BlockChecks(BinaryDayLayout layout)
{
    // What Ensure returns when every block matched: no block starts at offset 0, where the header is.
    internal const long NoneDamaged = 0;

    private readonly long[] _verified = new long[BitmapWords(layout.BlockCount)];
    private readonly long[] _damaged = new long[BitmapWords(layout.BlockCount)];

    /// <summary>Called once per damaged block, with its offset, by the first lookup that finds it. Set before the lookup is shared.</summary>
    internal Action<long>? Damaged { get; set; }

    /// <summary>The 64-bit words of a bitmap with one bit for each of <paramref name="blockCount"/> blocks.</summary>
    internal static int BitmapWords(long blockCount) => (int)((blockCount + 63) / 64);

    /// <summary>Whether a lookup checked block <paramref name="block"/> against the table and found it intact.</summary>
    internal bool IsVerified(long block) => (Volatile.Read(ref _verified[Word(block)]) & Bit(block)) != 0;

    /// <summary>Whether a lookup checked every one of the <paramref name="count"/> blocks from <paramref name="first"/> on and found them intact.</summary>
    internal bool AreVerified(long first, long count)
    {
        for (var i = 0L; i < count; i++)
        {
            if (!IsVerified(first + i))
                return false;
        }

        return true;
    }

    // Checks the blocks of the mapped bytes [offset, offset + length) (length at least 1) that no lookup checked yet; returns the offset of
    // the first one that doesn't match the table, or NoneDamaged. It answers at once for a range inside one block a lookup checked
    // already, as an index slot nearly always is (#547); the loop takes the rest. Not marked for inlining: forced into both reads of a
    // lookup, it used up the .NET 10 JIT's inlining budget there and left IsVerified a call, and the disk store's lookups were slower.
    internal long Ensure(MappedView view, long offset, int length)
    {
        var first = BlockTable.Of(offset);
        var last = BlockTable.Of(offset + length - 1);
        if (first == last && IsVerified(first))
            return NoneDamaged;

        return EnsureBlocks(view, first, last);
    }

    // Checks the blocks first to last (both included) that no lookup checked yet; returns the offset of the first one that doesn't match
    // the table, or NoneDamaged.
    private long EnsureBlocks(MappedView view, long first, long last)
    {
        for (var block = first; block <= last; block++)
        {
            if (!IsVerified(block) && !Check(view, block))
                return BlockTable.Offset(block);
        }

        return NoneDamaged;
    }

    // Checks the blocks of `blocks` (whole blocks, the first one block `first`) that no lookup checked yet, against `entries` (their
    // table entries, in the same order); returns the offset of the first one that doesn't match, or NoneDamaged.
    internal long Ensure(ReadOnlySpan<byte> blocks, ReadOnlySpan<byte> entries, long first)
    {
        var count = blocks.Length / BinaryDayFormat.BlockSize;
        for (var i = 0; i < count; i++)
        {
            var block = first + i;
            if (!IsVerified(block) && !Record(block, BlockTable.Hash(blocks.Slice(i * BinaryDayFormat.BlockSize, BinaryDayFormat.BlockSize)),
                BlockTable.Entry(entries, i)))
            {
                return BlockTable.Offset(block);
            }
        }

        return NoneDamaged;
    }

    /// <summary>
    /// Marks block <paramref name="block"/> as intact when <paramref name="actual"/>, the checksum of its bytes, is its table entry
    /// <paramref name="expected"/>. A block that doesn't match isn't marked and its damage isn't reported: the opening of a day reads
    /// ranges before anything listens, and a lookup that needs the block reports it with <see cref="Report"/>.
    /// </summary>
    /// <returns>Whether the block matched.</returns>
    internal bool Verify(long block, ulong actual, ulong expected)
    {
        if (actual != expected)
            return false;

        Set(_verified, block);
        return true;
    }

    /// <summary>Tells the store that block <paramref name="block"/> is damaged, unless it heard of it already.</summary>
    internal void Report(long block)
    {
        if (Set(_damaged, block))
            Damaged?.Invoke(BlockTable.Offset(block));
    }

    // A block's check against its table entry in the mapped file; the first lookup to find it damaged tells the store.
    private bool Check(MappedView view, long block)
        => Record(block, BlockTable.Hash(view.Read(BlockTable.Offset(block), BinaryDayFormat.BlockSize)),
            BlockTable.Entry(view.Read(layout.TableOffset, (int)layout.TableLength), block));

    // A block's check against its table entry; the first lookup to find it damaged tells the store.
    private bool Record(long block, ulong actual, ulong expected)
    {
        if (Verify(block, actual, expected))
            return true;

        Report(block);
        return false;
    }

    // The word of a block's bit (blocks are never negative, so the division is the shift a 64-bit word needs).
    private static long Word(long block) => block / 64;

    // The bit of a block in its word: a long's shift count is taken modulo 64.
    private static long Bit(long block) => 1L << (int)block;

    // Sets a block's bit; true when this call set it, false when it was set already.
    private static bool Set(long[] words, long block)
    {
        ref var word = ref words[Word(block)];
        var bit = Bit(block);
        while (true)
        {
            var current = Volatile.Read(ref word);
            if ((current & bit) != 0)
                return false;
            if (Interlocked.CompareExchange(ref word, current | bit, current) == current)
                return true;
        }
    }
}
