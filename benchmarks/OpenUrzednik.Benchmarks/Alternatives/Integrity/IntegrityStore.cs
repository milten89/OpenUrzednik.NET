using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;

using OpenUrzednik.Benchmarks.Alternatives.Lookup;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>
/// #505's prototype of the disk store's day: the day file mapped as the package maps it (the 64K prefix index, then a binary search of
/// the bucket), with each variant's check of the file (<see cref="IntegrityMode"/>). Damage shows as an <see cref="InvalidDataException"/>
/// from the opening or the lookup that finds it, where the package would return a damaged-day error.
/// </summary>
/// <remarks>
/// <para>Opening checks what the package checks today without the checksum (the header, the day, the length against the counts, the
/// masks), then:</para>
/// <list type="bullet">
/// <item>a table variant checks the table against its checksum (a two-level file only its level 0), and the blocks of the masks, which
/// the opening reads;</item>
/// <item><see cref="IntegrityMode.FullXxh128"/> hashes the whole file through the mapping in 256 KiB chunks (the package's buffer) and
/// runs the package's order and index checks on the same chunks: a lower bound of #486's validator, which copies each chunk out of the
/// mapping first;</item>
/// <item><see cref="IntegrityMode.FullBlocks"/> checks every block against the table.</item>
/// </list>
/// <para>A lookup checks the blocks under the index slots and the bucket it reads, before it reads them: on every lookup
/// (<see cref="IntegrityMode.EveryTouch"/>) or once per block (<see cref="IntegrityMode.Lazy"/>, a bitmap). The prototype isn't
/// thread-safe (<see cref="IHashStore"/>): the package would set a bitmap's bit with <c>Interlocked</c> after the check, which costs
/// only on a block's first check; reading the bit is a plain load on x64 either way.</para>
/// </remarks>
internal sealed unsafe class IntegrityStore : IHashStore
{
    private const int DataStart = BinaryDayFormat.HeaderLength;
    private const int ChunkLength = BinaryDayFormat.IndexLength;

    private readonly MappedFile _day;
    private readonly MappedFile? _sidecar;
    private readonly DataSet _data;
    private bool _checkOnLookup;
    private bool _lazy;
    private BlockHash _hash;
    private int _entrySize;
    private int _blockSize;
    private int _shift;
    private byte* _table;
    private long _tableLength;
    private byte* _level0;
    private long[] _verified = [];
    private long[] _pagesVerified = [];
    private long _dataEnd;
    private long _activeCount;
    private long _exemptCount;
    private BinaryDayLayout _layout;

    private IntegrityStore(IntegrityVariant variant, string dayPath, string? sidecarPath, DataSet data)
    {
        _data = data;
        _day = new MappedFile(dayPath);
        try
        {
            if (sidecarPath is not null)
                _sidecar = new MappedFile(sidecarPath);
            Initialize(variant);
        }
        catch (InvalidDataException)
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The masks the opening read (as the package's day info holds them).</summary>
    internal IReadOnlyList<string> Masks { get; private set; } = [];

    /// <summary>How many block checksums this store computed (the opening's included).</summary>
    internal long BlocksChecked { get; private set; }

    /// <summary>How many table pages a two-level store checked against level 0.</summary>
    internal long TablePagesChecked { get; private set; }

    public long SizeInBytes => _day.Length + (_sidecar?.Length ?? 0);

    /// <summary>Opens <paramref name="variant"/> over its files; throws <see cref="InvalidDataException"/> on damage the opening finds.</summary>
    internal static IntegrityStore Open(IntegrityVariant variant, string dayPath, string? sidecarPath, DataSet data)
    {
        if (variant.Mode == IntegrityMode.Library)
            throw new ArgumentException("The library's store isn't a prototype: use LibraryHotStore.", nameof(variant));
        if (variant.HasTable && !BlockHashes.IsSupported(variant.Hash))
            throw new NotSupportedException(variant.Hash + " isn't available on this runtime.");
        return new IntegrityStore(variant, dayPath, sidecarPath, data);
    }

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = (bytes[0] << 8) | bytes[1];
        if (Contains(BinaryDayFormat.ActiveListOffset, _activeCount, _layout.ActiveIndexOffset, prefix, bytes))
            return WhiteListFlatFileList.Active;
        if (Contains(_layout.ExemptListOffset, _exemptCount, _layout.ExemptIndexOffset, prefix, bytes))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose()
    {
        _sidecar?.Dispose();
        _day.Dispose();
    }

    private static InvalidDataException Damaged(string what) => new("The day file is damaged: " + what + ".");

    private static int Log2(int value)
    {
        var shift = 0;
        while ((1 << shift) < value)
            shift++;
        if ((1 << shift) != value)
            throw Damaged("the block size isn't a power of two");
        return shift;
    }

    private static long AlignUp(long value) => (value + IntegrityImages.Page - 1) / IntegrityImages.Page * IntegrityImages.Page;

    private void Initialize(IntegrityVariant variant)
    {
        if (_day.Length < BinaryDayFormat.HeaderLength)
            throw Damaged("shorter than its header");
        var header = new ReadOnlySpan<byte>(_day.Base, BinaryDayFormat.HeaderLength);
        var inFile = variant.Placement is TablePlacement.InFile or TablePlacement.TwoLevel;
        var read = ReadHeader(header, inFile);
        _layout = read.Layout;
        _dataEnd = _layout.FileLength;
        _activeCount = read.ActiveCount;
        _exemptCount = read.ExemptCount;
        if (!inFile && _day.Length != _dataEnd)
            throw Damaged("its length doesn't match the counts");

        switch (variant.Mode)
        {
            case IntegrityMode.FullXxh128:
                CheckWhole(header);
                break;
            case IntegrityMode.Lazy:
            case IntegrityMode.EveryTouch:
            case IntegrityMode.FullBlocks:
                OpenTable(variant, header);
                break;
        }

        if (variant.Mode == IntegrityMode.FullBlocks)
            CheckAllBlocks();

        ReadMasks(read.MaskCount);
    }

    // The header's shared fields with the package's parser (a format-2 header as format 1's), and the day.
    private BinaryDayHeader ReadHeader(ReadOnlySpan<byte> header, bool inFile)
    {
        Span<byte> version1 = stackalloc byte[BinaryDayFormat.HeaderLength];
        if (inFile)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(BinaryDayFormat.VersionOffset)) != InFileLayout.Version)
                throw Damaged("not a format-2 file");
            InFileLayout.AsVersion1(header, version1);
        }
        else
        {
            header.CopyTo(version1);
        }

        if (BinaryDayHeader.TryRead(version1, out var read) is { } field)
            throw Damaged("invalid header field " + field);
        if (read.Date.DayNumber != _data.Day.DayNumber)
            throw Damaged("another day than its name");
        return read;
    }

    private void CheckAllBlocks()
    {
        var blocks = (_dataEnd - DataStart + _blockSize - 1) >> _shift;
        for (var block = 0L; block < blocks; block++)
            CheckBlock(block);
        _checkOnLookup = false;
    }

    // The table's checksum (a two-level file: level 0's), and the table's fields against the counts.
    private void OpenTable(IntegrityVariant variant, ReadOnlySpan<byte> header)
    {
        _checkOnLookup = true;
        _lazy = variant.Mode == IntegrityMode.Lazy;
        _hash = variant.Hash;
        _entrySize = BlockHashes.EntrySize(_hash);
        var blocks = variant.Placement == TablePlacement.Sidecar ? OpenSidecar(variant, header) : OpenInFile(variant, header);
        _verified = new long[(blocks + 63) / 64];
    }

    // A format-2 file's table fields, then its checksum (the table's, or a two-level file's level 0's) against the header's.
    private long OpenInFile(IntegrityVariant variant, ReadOnlySpan<byte> header)
    {
        _blockSize = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(InFileLayout.BlockSizeOffset));
        _shift = Log2(_blockSize);
        var blocks = (_dataEnd - DataStart + _blockSize - 1) >> _shift;
        if (BinaryPrimitives.ReadInt32LittleEndian(header.Slice(InFileLayout.HashOffset)) != (int)_hash)
            throw Damaged("another block checksum than expected");
        var tableOffset = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(InFileLayout.TableOffsetOffset));
        _tableLength = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(InFileLayout.TableLengthOffset));
        var level0Offset = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(InFileLayout.Level0OffsetOffset));
        var level0Length = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(InFileLayout.Level0LengthOffset));
        var twoLevel = variant.Placement == TablePlacement.TwoLevel;
        var pages = (_tableLength + IntegrityImages.Page - 1) / IntegrityImages.Page;
        var tableFits = tableOffset == AlignUp(_dataEnd) && _tableLength == blocks * _entrySize;
        var level0Fits = twoLevel ? level0Offset == tableOffset + _tableLength && level0Length == pages * sizeof(ulong) : level0Length == 0;
        if (!tableFits || !level0Fits || _day.Length != tableOffset + _tableLength + level0Length)
            throw Damaged("the table's place doesn't match the counts");

        _table = _day.Base + tableOffset;
        var covered = twoLevel
            ? new ReadOnlySpan<byte>(_day.Base + level0Offset, (int)level0Length)
            : new ReadOnlySpan<byte>(_table, (int)_tableLength);
        if (!InFileLayout.Checksum(header, covered).AsSpan().SequenceEqual(header.Slice(BinaryDayFormat.ChecksumOffset, InFileLayout.ChecksumLength)))
            throw Damaged("the block table doesn't match the header's checksum");
        if (twoLevel)
        {
            _level0 = _day.Base + level0Offset;
            _pagesVerified = new long[(pages + 63) / 64];
        }

        return blocks;
    }

    // The sidecar's own checksum, then its copy of the day file's header (a stale sidecar, of another file of the day, doesn't match).
    private long OpenSidecar(IntegrityVariant variant, ReadOnlySpan<byte> header)
    {
        var sidecar = _sidecar ?? throw new InvalidOperationException("A sidecar variant needs its sidecar.");
        if (sidecar.Length < SidecarLayout.HeaderLength)
            throw Damaged("the sidecar is shorter than its header");
        var bytes = new ReadOnlySpan<byte>(sidecar.Base, checked((int)sidecar.Length));
        _blockSize = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(SidecarLayout.BlockSizeOffset));
        _shift = Log2(_blockSize);
        var blocks = (_dataEnd - DataStart + _blockSize - 1) >> _shift;
        _tableLength = blocks * _entrySize;
        var formatFits = bytes.Slice(0, SidecarLayout.Magic.Length).SequenceEqual(SidecarLayout.Magic)
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(SidecarLayout.VersionOffset)) == SidecarLayout.Version
            && BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(SidecarLayout.HashOffset)) == (int)variant.Hash;
        var countsFit = BinaryPrimitives.ReadInt64LittleEndian(bytes.Slice(SidecarLayout.BlockCountOffset)) == blocks
            && BinaryPrimitives.ReadInt64LittleEndian(bytes.Slice(SidecarLayout.DayLengthOffset)) == _dataEnd
            && sidecar.Length == SidecarLayout.HeaderLength + _tableLength;
        if (!formatFits || !countsFit)
            throw Damaged("the sidecar's fields don't match the day file");

        if (!bytes.Slice(SidecarLayout.OwnHeaderLength, SidecarLayout.DayHeaderLength).SequenceEqual(header.Slice(0, SidecarLayout.DayHeaderLength)))
            throw Damaged("the sidecar is stale (another day file's header)");
        if (!SidecarLayout.Checksum(bytes).AsSpan().SequenceEqual(bytes.Slice(SidecarLayout.ChecksumOffset, SidecarLayout.ChecksumLength)))
            throw Damaged("the sidecar doesn't match its checksum");
        _table = sidecar.Base + SidecarLayout.HeaderLength;
        return blocks;
    }

    // Today's full check after #486: XXH128 over [4096, end) and the header's first 96 bytes, the order of both lists and both indexes.
    private void CheckWhole(ReadOnlySpan<byte> header)
    {
        var expected = File.ReadAllBytes(IntegrityImages.Xxh128Path(_data));
        var hasher = new XxHash128();
        var active = new SortedHashScanner();
        var exempt = new SortedHashScanner();
        ScanList(BinaryDayFormat.ActiveListOffset, _activeCount, active, hasher);
        ScanList(_layout.ExemptListOffset, _exemptCount, exempt, hasher);
        var index = new byte[BinaryDayFormat.IndexLength];
        var activeIndex = new ReadOnlySpan<byte>(_day.Base + _layout.ActiveIndexOffset, BinaryDayFormat.IndexLength);
        var exemptIndex = new ReadOnlySpan<byte>(_day.Base + _layout.ExemptIndexOffset, BinaryDayFormat.IndexLength);
        hasher.Append(activeIndex);
        active.WriteIndex(index);
        var indexesValid = activeIndex.SequenceEqual(index);
        hasher.Append(exemptIndex);
        exempt.WriteIndex(index);
        indexesValid &= exemptIndex.SequenceEqual(index);
        hasher.Append(new ReadOnlySpan<byte>(_day.Base + _layout.MasksOffset, (int)(_dataEnd - _layout.MasksOffset)));
        hasher.Append(header.Slice(0, BinaryDayFormat.ChecksumOffset));
        if (!hasher.GetHashAndReset().AsSpan().SequenceEqual(expected))
            throw Damaged("it doesn't match its XXH128");
        if (!active.IsSorted || !exempt.IsSorted || !indexesValid)
            throw Damaged("a list or an index is out of order");
    }

    private void ScanList(long offset, long count, SortedHashScanner scanner, XxHash128 hasher)
    {
        var remaining = count * WhiteListFlatFileHash.Size;
        var position = _day.Base + offset;
        while (remaining != 0)
        {
            var length = (int)Math.Min(ChunkLength, remaining);
            var chunk = new ReadOnlySpan<byte>(position, length);
            hasher.Append(chunk);
            scanner.Add(chunk);
            position += length;
            remaining -= length;
        }
    }

    private void ReadMasks(int count)
    {
        var length = count * BinaryDayFormat.MaskLength;
        if (_checkOnLookup && length != 0)
            Ensure(_layout.MasksOffset, length);
        var bytes = new ReadOnlySpan<byte>(_day.Base + _layout.MasksOffset, length).ToArray();
        var masks = new string[count];
        for (var i = 0; i < count; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(bytes.AsSpan(offset, BinaryDayFormat.MaskLength)))
                throw Damaged("an invalid mask");
            masks[i] = Encoding.ASCII.GetString(bytes, offset, BinaryDayFormat.MaskLength);
        }

        Masks = masks;
    }

    private bool Contains(long listOffset, long count, long indexOffset, int prefix, ReadOnlySpan<byte> hash)
    {
        // The bucket of the prefix: from its slot to the next slot, or to the list's end for the last slot.
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        var slotOffset = indexOffset + ((long)prefix * sizeof(uint));
        var slotLength = (last ? 1 : 2) * sizeof(uint);
        if (_checkOnLookup)
            Ensure(slotOffset, slotLength);
        var slots = new ReadOnlySpan<byte>(_day.Base + slotOffset, slotLength);
        long start = BinaryPrimitives.ReadUInt32LittleEndian(slots);
        long end = last ? count : BinaryPrimitives.ReadUInt32LittleEndian(slots.Slice(sizeof(uint)));
        if (start > end || end > count || end - start > int.MaxValue / WhiteListFlatFileHash.Size)
            throw Damaged("an index slot points outside its list");
        if (start == end)
            return false;

        var bucketOffset = listOffset + (start * WhiteListFlatFileHash.Size);
        var bucketLength = (int)(end - start) * WhiteListFlatFileHash.Size;
        if (_checkOnLookup)
            Ensure(bucketOffset, bucketLength);
        return HashStores.BucketContains(new ReadOnlySpan<byte>(_day.Base + bucketOffset, bucketLength), hash);
    }

    // Checks the blocks under [offset, offset + length), each once (Lazy) or each time (EveryTouch).
    private void Ensure(long offset, int length)
    {
        var first = (offset - DataStart) >> _shift;
        var last = (offset + length - 1 - DataStart) >> _shift;
        for (var block = first; block <= last; block++)
        {
            if (!_lazy)
            {
                CheckBlock(block);
                continue;
            }

            ref var word = ref _verified[block >> 6];
            var bit = 1L << (int)(block & 63);
            if ((word & bit) != 0)
                continue;
            CheckBlock(block);
            word |= bit;
        }
    }

    private void CheckBlock(long block)
    {
        var start = DataStart + (block << _shift);
        var length = (int)Math.Min(_blockSize, _dataEnd - start);
        var actual = BlockHashes.Compute(_hash, new ReadOnlySpan<byte>(_day.Base + start, length));
        if (_level0 != null)
            EnsureTablePage(block);
        BlocksChecked++;
        if (actual != BlockHashes.Read(_hash, new ReadOnlySpan<byte>(_table, (int)_tableLength), block))
            throw Damaged(FormattableString.Invariant($"block {block} doesn't match its checksum"));
    }

    // A two-level table: the table's 4 KiB page holding the block's entry, against level 0, once.
    private void EnsureTablePage(long block)
    {
        var page = (block * _entrySize) / IntegrityImages.Page;
        ref var word = ref _pagesVerified[page >> 6];
        var bit = 1L << (int)(page & 63);
        if ((word & bit) != 0)
            return;
        var start = page * IntegrityImages.Page;
        var length = (int)Math.Min(IntegrityImages.Page, _tableLength - start);
        var actual = XxHash3.HashToUInt64(new ReadOnlySpan<byte>(_table + start, length));
        TablePagesChecked++;
        if (actual != BinaryPrimitives.ReadUInt64LittleEndian(new ReadOnlySpan<byte>(_level0 + (page * sizeof(ulong)), sizeof(ulong))))
            throw Damaged(FormattableString.Invariant($"table page {page} doesn't match level 0"));
        word |= bit;
    }
}

/// <summary>
/// The package's <see cref="WhiteListFlatFileDiskStore"/> over a directory that already holds the day (#505's <c>Library</c> variant):
/// a new store's first lookup maps the file and checks it whole, as in a new process. A damaged day shows as an
/// <see cref="InvalidDataException"/>, as the prototypes report it.
/// </summary>
internal sealed class LibraryHotStore : IHashStore
{
    private readonly WhiteListFlatFileDiskStore _store;
    private readonly DateTime _day;
    private readonly WhiteListFlatFileHash[] _one = new WhiteListFlatFileHash[1];

    private LibraryHotStore(WhiteListFlatFileDiskStore store, DateTime day, string path)
    {
        _store = store;
        _day = day;
        SizeInBytes = DataSet.SizeOf(path);
    }

    public long SizeInBytes { get; }

    internal static LibraryHotStore Open(string directory, DateOnly day)
    {
        var date = new DateTime(day.Year, day.Month, day.Day);
        return new LibraryHotStore(new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory }), date,
            IntegrityImages.HotDayPath(directory, day));
    }

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        _one[0] = hash;
        var result = _store.FindAsync(_day, _one).GetAwaiter().GetResult();
        if (!result.IsSuccess)
            throw new InvalidDataException("The library's store refused the day: " + result.Errors[0].Message);
        return result.Value.List;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose() => _store.Dispose();
}
