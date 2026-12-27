using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/>: its binary day file mapped into memory (ADR-0027). A lookup reads the 16-bit
/// prefix's slot of a list's index, then searches that bucket of the list (about 51 hashes in today's active list) by interpolation on
/// the hash's first eight bytes (<see cref="InterpolationSearch"/>); the operating system's page cache keeps the pages in use and shares
/// them between processes.
/// </summary>
/// <remarks>
/// <para>
/// Opening checks the header, the file's length against the counts, the header's checksum of the header and the block table (#506),
/// the blocks of the masks and the masks. A lookup then checks each block it reads against the table the first time it reads it, and
/// a bitmap remembers the blocks that matched, so later lookups read them without a check: a lookup answers only from blocks it
/// checked, and a damaged block fails only the lookups that read it (<see cref="WhiteListFlatFileBlockDamagedError"/>). Two lookups
/// that read a block for the first time at once may both check it; the bits are set atomically, so none is lost.
/// </para>
/// <para>
/// A table that doesn't match the header's checksum can't vouch for the blocks: <see cref="TableValid"/> is then
/// <see langword="false"/>, and the store checks the whole file through <see cref="OpenRead"/> instead (#497), then calls
/// <see cref="MarkAllVerified"/> if it passes (<see cref="DayDirectory"/>). The file can still change on disk while it is mapped, so
/// every read goes through <see cref="MappedView.Read"/>, which keeps it inside the file, and a bucket that an index entry puts outside
/// its list is reported as a damaged index.
/// </para>
/// </remarks>
internal sealed class MappedDayLookup : DayLookup
{
    // The bits of a key after the 16-bit prefix, the one the index is made of.
    private const int KeyBitsAfterPrefix = 48;

    private readonly MappedView _view;
    private readonly BinaryDayLayout _layout;
    private readonly BlockChecks _blocks;

    private MappedDayLookup(WhiteListFlatFileDayInfo info, MappedView view, BinaryDayLayout layout, BlockChecks blocks)
        : base(info)
    {
        _view = view;
        _layout = layout;
        _blocks = blocks;
    }

    /// <summary>
    /// Maps the day file at <paramref name="path"/> and reads its info.
    /// </summary>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/> or
    /// <see cref="WhiteListFlatFileCountMismatchError"/> for a file that doesn't fit its header.</returns>
    /// <exception cref="IOException">The file can't be opened or mapped (<see cref="FileNotFoundException"/> when it is gone).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<MappedDayLookup> Open(string path, DateOnly day)
        => Open(MappedView.Open(path, BinaryDayFormat.HeaderLength), day);

    /// <summary>
    /// Reads the info of a mapped day file. The lookup takes <paramref name="view"/> on success; a failure or an exception unmaps it.
    /// </summary>
    /// <param name="view">The mapped day file, or <see langword="null"/> for a file shorter than its header.</param>
    /// <param name="day">The day its name says it holds.</param>
    internal static OpenUrzednikResult<MappedDayLookup> Open(MappedView? view, DateOnly day)
    {
        using var guard = new DisposeGuard<MappedView>(view);
        if (!guard.HasValue)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file is shorter than its header.", "headerLength"));

        var opened = Read(guard.Value, day);
        if (opened.IsSuccess)
            guard.Release();
        return opened;
    }

    /// <summary>A read-only stream over the whole mapped file (<see cref="MappedView.OpenRead"/>), for the store's check of the file.</summary>
    internal Stream OpenRead() => _view.OpenRead();

    /// <summary>The mapped file's length in bytes.</summary>
    internal long FileLength => _view.Length;

    /// <summary>The mapped file's last write time (UTC), read when it was mapped (<see cref="MappedView.LastWriteTimeUtc"/>).</summary>
    internal DateTime LastWriteTimeUtc => _view.LastWriteTimeUtc;

    /// <summary>
    /// Whether the block table matched the header's checksum when the file was opened. When it didn't, a block is checked against a
    /// table nothing vouches for until <see cref="MarkAllVerified"/>: the store checks the whole file and marks every block before any
    /// lookup reads the day.
    /// </summary>
    internal bool TableValid => _blocks.TableValid;

    /// <summary>
    /// Called once per damaged block, with its offset, by the first lookup that finds it; the store logs it. Set before the lookup is
    /// shared.
    /// </summary>
    internal Action<long>? OnBlockDamaged
    {
        get => _blocks.Damaged;
        set => _blocks.Damaged = value;
    }

    /// <summary>Whether a lookup checked block <paramref name="block"/> against the table and found it intact.</summary>
    internal bool IsVerified(long block) => _blocks.IsVerified(block);

    /// <summary>Marks every block as checked, after a check of the whole file passed (<see cref="TableValid"/> is false).</summary>
    internal void MarkAllVerified() => _blocks.MarkAllVerified();

    /// <inheritdoc />
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The lookup owns the view: Open hands it over on success.")]
    public override void Dispose() => _view.Dispose();

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = (bytes[0] << 8) | bytes[1];
        long count;
        long listOffset;
        long indexOffset;
        if (list == WhiteListFlatFileList.Active)
        {
            count = Info.ActiveCount;
            listOffset = BinaryDayFormat.ActiveListOffset;
            indexOffset = _layout.ActiveIndexOffset;
        }
        else
        {
            count = Info.ExemptCount;
            listOffset = _layout.ExemptListOffset;
            indexOffset = _layout.ExemptIndexOffset;
        }

        // The bucket of the prefix: from its slot to the next slot, or to the list's end for the last slot. Each read checks its blocks
        // first.
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        var slotOffset = indexOffset + ((long)prefix * sizeof(uint));
        var slotLength = (last ? 1 : 2) * sizeof(uint);
        damagedOffset = _blocks.Ensure(_view, slotOffset, slotLength);
        if (damagedOffset != BlockChecks.NoneDamaged)
            return BlockDamaged;

        var slot = _view.Read(slotOffset, slotLength);
        long start = BinaryPrimitives.ReadUInt32LittleEndian(slot);
        long end = last ? count : BinaryPrimitives.ReadUInt32LittleEndian(slot.Slice(sizeof(uint)));
        if (!IsBucket(start, end, count))
            return Damaged;

        // An empty bucket reads nothing, so it checks no block: the block where it would start may hold another bucket.
        if (start == end)
            return Missing;

        var bucketOffset = listOffset + (start * WhiteListFlatFileHash.Size);
        var bucketLength = (int)(end - start) * WhiteListFlatFileHash.Size;
        damagedOffset = _blocks.Ensure(_view, bucketOffset, bucketLength);
        if (damagedOffset != BlockChecks.NoneDamaged)
            return BlockDamaged;

        var bucket = _view.Read(bucketOffset, bucketLength);
        var lowKey = BucketLowKey(prefix);
        return Search(bucket, bytes, lowKey, BucketHighKey(lowKey)) ? Found : Missing;
    }

    /// <summary>
    /// Whether [<paramref name="start"/>, <paramref name="end"/>) is a bucket of a list of <paramref name="count"/> hashes that one span
    /// can hold. A list may hold 2^26 hashes (<see cref="FlatFileLimits.MaxListCount"/>), but a span holds at most 2^25 - 1 of them, so a
    /// longer bucket is a damaged index too: no real day has one.
    /// </summary>
    internal static bool IsBucket(long start, long end, long count)
        => start <= end && end <= count && end - start <= int.MaxValue / WhiteListFlatFileHash.Size;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The new lookup goes to the caller inside the result.")]
    private static OpenUrzednikResult<MappedDayLookup> Read(MappedView view, DateOnly day)
    {
        var headerBytes = view.Read(0, BinaryDayFormat.HeaderLength);
        var invalidField = BinaryDayHeader.TryRead(headerBytes, out var header);
        if (invalidField is not null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file has an invalid header.", invalidField));
        if (header.Date.DayNumber != day.DayNumber)
        {
            return Fail(new WhiteListFlatFileDateMismatchError("The hot store's day file holds another day than its name.", day.ToPublicDate(),
                header.Date.ToPublicDate()));
        }

        var layout = header.Layout;
        if (view.Length != layout.FileLength)
        {
            return Fail(new WhiteListFlatFileCountMismatchError("The hot store's day file's length doesn't match the counts in its header.",
                header.ActiveCount, header.ExemptCount, header.MaskCount, layout.FileLength, view.Length));
        }

        // The table vouches for the blocks only when the header's checksum covers it; the opening then checks the blocks of the masks,
        // which it reads (with the zeros after them).
        var blocks = new BlockChecks(layout, TableMatches(headerBytes, view.Read(layout.TableOffset, (int)layout.TableLength)));
        var masksLength = header.MaskCount * BinaryDayFormat.MaskLength;
        var damagedOffset = blocks.TableValid
            ? blocks.Ensure(view, layout.MasksOffset, (int)(layout.TableOffset - layout.MasksOffset))
            : BlockChecks.NoneDamaged;
        if (damagedOffset != BlockChecks.NoneDamaged)
        {
            return Fail(new WhiteListFlatFileBlockDamagedError("A block of the hot store's day file that holds its masks doesn't match its checksum.",
                damagedOffset));
        }

        // Copied once per opening: the masks become strings of the day's info.
        var maskBytes = view.Read(layout.MasksOffset, masksLength).ToArray();
        var masks = new string[header.MaskCount];
        for (var i = 0; i < masks.Length; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(maskBytes.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds an invalid mask.", "masks"));
            masks[i] = Encoding.ASCII.GetString(maskBytes, offset, BinaryDayFormat.MaskLength);
        }

        var info = new WhiteListFlatFileDayInfo(header.Date.ToPublicDate(), header.TransformationCount, masks, header.ActiveCount, header.ExemptCount);
        return new OpenUrzednikResult<MappedDayLookup>(new MappedDayLookup(info, view, layout, blocks));
    }

    // Whether the header's checksum matches the header and the table.
    private static bool TableMatches(ReadOnlySpan<byte> header, ReadOnlySpan<byte> table)
    {
        Span<byte> actual = stackalloc byte[BinaryDayFormat.ChecksumLength];
        BlockTable.Checksum(header, table, actual);
        return actual.SequenceEqual(header.Slice(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength));
    }

    /// <summary>The lowest key (a hash's first eight bytes, big-endian) of the bucket of <paramref name="prefix"/>: the prefix, then zeros.</summary>
    internal static ulong BucketLowKey(int prefix) => (ulong)prefix << KeyBitsAfterPrefix;

    /// <summary>The highest key of the bucket whose lowest key is <paramref name="lowKey"/>: the prefix, then ones.</summary>
    internal static ulong BucketHighKey(ulong lowKey) => lowKey | ((1UL << KeyBitsAfterPrefix) - 1);

    // The bucket's hashes, 64 bytes each, are sorted by their bytes. Interpolation on the first eight bytes finds the first hash whose
    // key isn't below the hash's; the hashes with that key, which their other bytes tell apart, follow it.
    private static bool Search(ReadOnlySpan<byte> bucket, ReadOnlySpan<byte> hash, ulong lowKey, ulong highKey)
    {
        var count = bucket.Length / WhiteListFlatFileHash.Size;
        var key = BinaryPrimitives.ReadUInt64BigEndian(hash);
        for (var i = InterpolationSearch.LowerBound(default(Keys), bucket, count, lowKey, highKey, key);
            i < count && default(Keys).KeyAt(bucket, i) == key;
            i++)
        {
            if (bucket.Slice(i * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size).SequenceEqual(hash))
                return true;
        }

        return false;
    }

    // The keys of a bucket's bytes: each hash's first eight bytes, big-endian, as the file holds them.
    private readonly struct Keys : IHashKeys<byte>
    {
        public ulong KeyAt(ReadOnlySpan<byte> items, int index) => BinaryPrimitives.ReadUInt64BigEndian(items.Slice(index * WhiteListFlatFileHash.Size));
    }

    private static OpenUrzednikResult<MappedDayLookup> Fail(OpenUrzednikError error) => new(error);

    /// <summary>The 64-bit words of a bitmap with one bit for each of <paramref name="blockCount"/> blocks.</summary>
    internal static int BitmapWords(long blockCount) => (int)((blockCount + 63) / 64);

    // The blocks a day's lookups checked (#506): one bit per block that matched its table entry, and one per block that didn't, so the
    // store hears of each damaged block once. Bits are only ever set, each with a compare-and-swap on its 64-bit word, and read with a
    // volatile load: a lookup that misses a bit set meanwhile checks the block once more, never less.
    private sealed class BlockChecks(BinaryDayLayout layout, bool tableValid)
    {
        // What Ensure returns when every block matched: no block starts at offset 0, where the header is.
        internal const long NoneDamaged = 0;

        private readonly long[] _verified = new long[BitmapWords(layout.BlockCount)];
        private readonly long[] _damaged = new long[BitmapWords(layout.BlockCount)];

        internal bool TableValid { get; } = tableValid;

        internal Action<long>? Damaged { get; set; }

        internal bool IsVerified(long block) => (Volatile.Read(ref _verified[Word(block)]) & Bit(block)) != 0;

        internal void MarkAllVerified() => _verified.AsSpan().Fill(-1);

        // Checks the blocks of the bytes [offset, offset + length) (length at least 1) that no lookup checked yet; returns the offset of
        // the first one that doesn't match the table, or NoneDamaged.
        internal long Ensure(MappedView view, long offset, int length)
        {
            var last = BlockTable.Of(offset + length - 1);
            for (var block = BlockTable.Of(offset); block <= last; block++)
            {
                if (!IsVerified(block) && !Check(view, block))
                    return BlockTable.Offset(block);
            }

            return NoneDamaged;
        }

        // A block's check against its table entry; the first lookup to find it damaged tells the store.
        private bool Check(MappedView view, long block)
        {
            var blockOffset = BlockTable.Offset(block);
            var actual = BlockTable.Hash(view.Read(blockOffset, BinaryDayFormat.BlockSize));
            if (actual == BlockTable.Entry(view.Read(layout.TableOffset, (int)layout.TableLength), block))
            {
                Set(_verified, block);
                return true;
            }

            if (Set(_damaged, block))
                Damaged?.Invoke(blockOffset);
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
}
