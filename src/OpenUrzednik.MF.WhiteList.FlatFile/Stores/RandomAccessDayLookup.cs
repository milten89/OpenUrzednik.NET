using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/> read with file reads (<see cref="WhiteListFlatFileReadMethod.RandomAccess"/>,
/// ADR-0027): the two prefix indexes (256 KB each) are read once into memory, and a lookup then reads one bucket of the list it searches
/// (about 51 hashes in today's active list) with one positioned read and searches it like <see cref="MappedDayLookup"/> does. A bucket
/// of no hashes reads nothing. Nothing is mapped, so the day file's pages cost the process nothing beyond the page cache's own, which
/// counts against a container's memory limit only while it holds them and can always be dropped.
/// </summary>
/// <remarks>
/// <para>
/// Opening checks what <see cref="MappedDayLookup"/>'s opening checks (#506): the header, the file's length against the counts, the
/// header's checksum of the header and the block table, the blocks of the masks and the masks, and the zeros before the table. It also
/// checks the blocks of both indexes against the table while it copies them into memory. A block of an index that doesn't match fails
/// only the lookups that need it (<see cref="WhiteListFlatFileBlockDamagedError"/>), as a damaged block of a list does; the first such
/// lookup tells the store. The table itself isn't kept: the first lookup that reads a block of a list reads the block's table entry too,
/// and the lookups after it read the bucket alone.
/// </para>
/// <para>
/// A lookup answers only from bytes it checked: it reads the whole blocks its bucket lies in, checks those no lookup checked yet, and
/// searches the bucket in the bytes it checked. The file can still change on disk while it is open, so a bucket that an index entry
/// puts outside its list is reported as a damaged index, and a read that finds the file shorter than it was opened throws
/// <see cref="EndOfStreamException"/>.
/// </para>
/// </remarks>
internal sealed class RandomAccessDayLookup : FileDayLookup
{
    private readonly PositionedFile _file;
    private readonly BinaryDayLayout _layout;
    private readonly uint[] _activeIndex;
    private readonly uint[] _exemptIndex;

    // The blocks of the indexes that didn't match the table when the opening copied them: empty for an intact file.
    private readonly HashSet<long> _damagedIndexBlocks;

    private RandomAccessDayLookup(WhiteListFlatFileDayInfo info, PositionedFile file, BinaryDayLayout layout, BlockChecks blocks,
        uint[] activeIndex, uint[] exemptIndex, HashSet<long> damagedIndexBlocks)
        : base(info, blocks)
    {
        _file = file;
        _layout = layout;
        _activeIndex = activeIndex;
        _exemptIndex = exemptIndex;
        _damagedIndexBlocks = damagedIndexBlocks;
    }

    /// <summary>The pool the lookups rent their bucket buffers from; tests count what they rent and return.</summary>
    internal ArrayPool<byte> Buffers { get; set; } = ArrayPool<byte>.Shared;

    /// <inheritdoc />
    internal override long FileLength => _file.Length;

    /// <inheritdoc />
    internal override DateTime LastWriteTimeUtc => _file.LastWriteTimeUtc;

    /// <summary>
    /// Opens the day file at <paramref name="path"/> and reads its info and both prefix indexes.
    /// </summary>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/>,
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, <see cref="WhiteListFlatFileChecksumMismatchError"/> or
    /// <see cref="WhiteListFlatFileBlockDamagedError"/> for a file that doesn't fit its header or its table.</returns>
    /// <exception cref="IOException">The file can't be opened or read (<see cref="FileNotFoundException"/> when it is gone,
    /// <see cref="EndOfStreamException"/> when it is shorter than its header says).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<RandomAccessDayLookup> Open(string path, DateOnly day)
        => Open(PositionedFile.Open(path, BinaryDayFormat.HeaderLength), day);

    /// <summary>
    /// Reads the info and the indexes of an open day file. The lookup takes <paramref name="file"/> on success; a failure or an
    /// exception closes it.
    /// </summary>
    /// <param name="file">The open day file, or <see langword="null"/> for a file shorter than its header.</param>
    /// <param name="day">The day its name says it holds.</param>
    internal static OpenUrzednikResult<RandomAccessDayLookup> Open(PositionedFile? file, DateOnly day)
    {
        using var guard = new DisposeGuard<PositionedFile>(file);
        if (!guard.HasValue)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file is shorter than its header.", "headerLength"));

        var opened = Read(guard.Value, day);
        if (opened.IsSuccess)
            guard.Release();
        return opened;
    }

    /// <inheritdoc />
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The lookup owns the file: Open hands it over on success.")]
    public override void Dispose() => _file.Dispose();

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash, out long damagedOffset)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = (bytes[0] << 8) | bytes[1];
        long count;
        long listOffset;
        long indexOffset;
        uint[] index;
        if (list == WhiteListFlatFileList.Active)
        {
            count = Info.ActiveCount;
            listOffset = BinaryDayFormat.ActiveListOffset;
            indexOffset = _layout.ActiveIndexOffset;
            index = _activeIndex;
        }
        else
        {
            count = Info.ExemptCount;
            listOffset = _layout.ExemptListOffset;
            indexOffset = _layout.ExemptIndexOffset;
            index = _exemptIndex;
        }

        // The bucket of the prefix: from its slot to the next slot, or to the list's end for the last slot. The slot comes from memory,
        // from the bytes the opening checked, unless their block didn't match the table.
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        var slotOffset = indexOffset + ((long)prefix * sizeof(uint));
        var slotLength = (last ? 1 : 2) * sizeof(uint);
        damagedOffset = DamagedIndexBlock(slotOffset, slotLength);
        if (damagedOffset != BlockChecks.NoneDamaged)
            return BlockDamaged;

        long start = index[prefix];
        long end = last ? count : index[prefix + 1];
        if (!MappedDayLookup.IsBucket(start, end, count))
            return Damaged;

        // An empty bucket reads nothing, so it checks no block: the block where it would start may hold another bucket.
        if (start == end)
            return Missing;

        var bucketOffset = listOffset + (start * WhiteListFlatFileHash.Size);
        var bucketLength = (int)(end - start) * WhiteListFlatFileHash.Size;
        return SearchBucket(bucketOffset, bucketLength, bytes, prefix, out damagedOffset);
    }

    // The offset of the first block of [offset, offset + length) of an index that didn't match the table at the opening (the store
    // hears of it once), or NoneDamaged. An intact file has none, and the lookup pays one comparison.
    private long DamagedIndexBlock(long offset, int length)
    {
        if (_damagedIndexBlocks.Count == 0)
            return BlockChecks.NoneDamaged;

        var last = BlockTable.Of(offset + length - 1);
        for (var block = BlockTable.Of(offset); block <= last; block++)
        {
            if (_damagedIndexBlocks.Contains(block))
            {
                Blocks.Report(block);
                return BlockTable.Offset(block);
            }
        }

        return BlockChecks.NoneDamaged;
    }

    // Searches the bucket [offset, offset + length) (length at least 1) of a list for the hash. When every block the bucket lies in
    // was checked, one read of the bucket does; otherwise one read of those whole blocks and one of their table entries, which the
    // check needs, into the same buffer: the bucket is searched in the bytes that were checked.
    private int SearchBucket(long offset, int length, ReadOnlySpan<byte> hash, int prefix, out long damagedOffset)
    {
        damagedOffset = BlockChecks.NoneDamaged;
        var first = BlockTable.Of(offset);
        var blockCount = (int)(BlockTable.Of(offset + length - 1) - first + 1);
        var verified = Blocks.AreVerified(first, blockCount);
        var blocksLength = blockCount * BinaryDayFormat.BlockSize;
        var entriesLength = blockCount * BinaryDayFormat.BlockChecksumLength;
        var buffer = Buffers.Rent(verified ? length : blocksLength + entriesLength);
        try
        {
            var bucket = buffer.AsSpan(0, length);
            if (!verified)
            {
                var blocksOffset = BlockTable.Offset(first);
                _file.ReadExactly(blocksOffset, buffer, blocksLength);
                _file.ReadExactly(_layout.TableOffset + (first * BinaryDayFormat.BlockChecksumLength), buffer, blocksLength, entriesLength);
                damagedOffset = Blocks.Ensure(buffer.AsSpan(0, blocksLength), buffer.AsSpan(blocksLength, entriesLength), first);
                if (damagedOffset != BlockChecks.NoneDamaged)
                    return BlockDamaged;

                bucket = buffer.AsSpan((int)(offset - blocksOffset), length);
            }
            else
            {
                _file.ReadExactly(offset, buffer, length);
            }

            var lowKey = MappedDayLookup.BucketLowKey(prefix);
            return MappedDayLookup.Search(bucket, hash, lowKey, MappedDayLookup.BucketHighKey(lowKey)) ? Found : Missing;
        }
        finally
        {
            Buffers.Return(buffer);
        }
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The new lookup goes to the caller inside the result.")]
    private static OpenUrzednikResult<RandomAccessDayLookup> Read(PositionedFile file, DateOnly day)
    {
        var headerBytes = new byte[BinaryDayFormat.HeaderLength];
        file.ReadExactly(0, headerBytes, headerBytes.Length);
        var invalidField = BinaryDayHeader.TryRead(headerBytes, out var header);
        if (invalidField is not null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file has an invalid header.", invalidField));
        if (header.Date.DayNumber != day.DayNumber)
        {
            return Fail(new WhiteListFlatFileDateMismatchError("The hot store's day file holds another day than its name.", day.ToPublicDate(),
                header.Date.ToPublicDate()));
        }

        var layout = header.Layout;
        if (file.Length != layout.FileLength)
        {
            return Fail(new WhiteListFlatFileCountMismatchError("The hot store's day file's length doesn't match the counts in its header.",
                header.ActiveCount, header.ExemptCount, header.MaskCount, layout.FileLength, file.Length));
        }

        // The table vouches for the blocks only when the header's checksum covers it. It is read once, for that check, into a buffer
        // the opening returns.
        var mismatch = CheckHeaderChecksum(file, headerBytes, layout);
        if (mismatch is not null)
            return Fail(mismatch);

        var blocks = new BlockChecks(layout);
        var reader = new RangeReader(file, layout, blocks);
        var masksLength = header.MaskCount * BinaryDayFormat.MaskLength;
        var masksAndPadding = reader.Read(layout.MasksOffset, (int)(layout.TableOffset - layout.MasksOffset));
        if (reader.DamagedBlocks.Count != 0)
        {
            return Fail(new WhiteListFlatFileBlockDamagedError("A block of the hot store's day file that holds its masks doesn't match its checksum.",
                BlockTable.Offset(reader.DamagedBlocks.Min())));
        }

        if (!BlockTable.IsPadding(masksAndPadding.AsSpan(masksLength)))
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds other bytes than zeros before its block table.", "padding"));

        // Copied once per opening: the masks become strings of the day's info.
        var masks = new string[header.MaskCount];
        for (var i = 0; i < masks.Length; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(masksAndPadding.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds an invalid mask.", "masks"));
            masks[i] = Encoding.ASCII.GetString(masksAndPadding, offset, BinaryDayFormat.MaskLength);
        }

        var info = new WhiteListFlatFileDayInfo(header.Date.ToPublicDate(), header.TransformationCount, masks, header.ActiveCount, header.ExemptCount);
        var activeIndex = ToIndex(reader.Read(layout.ActiveIndexOffset, BinaryDayFormat.IndexLength));
        var exemptIndex = ToIndex(reader.Read(layout.ExemptIndexOffset, BinaryDayFormat.IndexLength));
        return new OpenUrzednikResult<RandomAccessDayLookup>(
            new RandomAccessDayLookup(info, file, layout, blocks, activeIndex, exemptIndex, reader.DamagedBlocks));
    }

    // The header's checksum against the header and the table, which is read into a rented buffer for it.
    private static WhiteListFlatFileChecksumMismatchError? CheckHeaderChecksum(PositionedFile file, byte[] headerBytes, BinaryDayLayout layout)
    {
        var tableLength = (int)layout.TableLength;
        var table = ArrayPool<byte>.Shared.Rent(tableLength);
        try
        {
            file.ReadExactly(layout.TableOffset, table, tableLength);
            return BinaryDayValidator.CheckHeaderChecksum(headerBytes, table.AsSpan(0, tableLength),
                "The hot store's day file's header and block table don't match their XXH128.");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(table);
        }
    }

    // A prefix index's entries, from its bytes.
    private static uint[] ToIndex(byte[] bytes)
    {
        var index = new uint[BinaryDayFormat.IndexEntries];
        for (var i = 0; i < index.Length; i++)
            index[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)));
        return index;
    }

    private static OpenUrzednikResult<RandomAccessDayLookup> Fail(OpenUrzednikError error) => new(error);

    // The opening's reads of the ranges it keeps (the masks, the indexes): a few blocks at a time into a buffer of its own, each
    // block checked against its table entry before its bytes are used. The blocks that match are marked, so lookups needn't check them
    // again; the ones that don't are collected, not reported: nothing listens yet.
    private sealed class RangeReader(PositionedFile file, BinaryDayLayout layout, BlockChecks blocks)
    {
        // Blocks a chunk holds (16 KiB with their entries), so that the opening allocates its one buffer, not a range's worth.
        private const int ChunkBlocks = 4;

        private readonly byte[] _chunk = new byte[ChunkBlocks * (BinaryDayFormat.BlockSize + BinaryDayFormat.BlockChecksumLength)];

        /// <summary>The blocks that didn't match the table.</summary>
        internal HashSet<long> DamagedBlocks { get; } = [];

        // The bytes [offset, offset + length) of the day file, which lie between the active list and the table, as the checked blocks
        // hold them.
        internal byte[] Read(long offset, int length)
        {
            var bytes = new byte[length];
            var last = BlockTable.Of(offset + length - 1);
            for (var block = BlockTable.Of(offset); block <= last; block += ChunkBlocks)
            {
                var count = (int)Math.Min(ChunkBlocks, last - block + 1);
                var blocksLength = count * BinaryDayFormat.BlockSize;
                var chunkOffset = BlockTable.Offset(block);
                file.ReadExactly(chunkOffset, _chunk, blocksLength);
                file.ReadExactly(layout.TableOffset + (block * BinaryDayFormat.BlockChecksumLength), _chunk, blocksLength,
                    count * BinaryDayFormat.BlockChecksumLength);
                for (var i = 0; i < count; i++)
                    Check(block + i, _chunk.AsSpan(i * BinaryDayFormat.BlockSize, BinaryDayFormat.BlockSize), _chunk.AsSpan(blocksLength), i);

                var from = Math.Max(offset, chunkOffset);
                var to = Math.Min(offset + length, chunkOffset + blocksLength);
                Buffer.BlockCopy(_chunk, (int)(from - chunkOffset), bytes, (int)(from - offset), (int)(to - from));
            }

            return bytes;
        }

        private void Check(long block, ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> entries, int index)
        {
            if (blocks.Verify(block, BlockTable.Hash(bytes), BlockTable.Entry(entries, index)))
                return;

            DamagedBlocks.Add(block);
        }
    }
}
