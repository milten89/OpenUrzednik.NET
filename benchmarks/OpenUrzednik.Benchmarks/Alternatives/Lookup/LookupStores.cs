using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

#if NET
using System.Numerics;
using System.Runtime.Intrinsics.X86;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.Lookup;

/// <summary>The search inside a day (#464, step 3), each over the same memory-mapped binary day file unless it says otherwise.</summary>
public enum LookupMethod
{
    /// <summary>ADR-0027's disk store: the 64K prefix index, then a binary search of the bucket with <c>SequenceCompareTo</c>.</summary>
    Baseline,

    /// <summary>The same bucket, a binary search on the first 8 bytes as a big-endian <see cref="ulong"/>, the other 56 only on a tie.</summary>
    PreCompare8,

    /// <summary>The same bucket, a branchless lower bound on the first 8 bytes (a conditional move per step).</summary>
    Branchless,

    /// <summary>The same bucket, interpolation on the first 8 bytes between the bucket's bounds (the hashes are uniform).</summary>
    InterpolationInBucket,

    /// <summary>
    /// The same bucket, searched by the package's own <c>InterpolationSearch.LowerBound</c> (#481): the first key not below the hash's on
    /// the bucket's bytes, then the hashes with that key. What the disk store runs, over the same data as the others.
    /// </summary>
    LibraryInterpolation,

    /// <summary>No index: interpolation over the whole list on the first 8 bytes.</summary>
    InterpolationWholeList,

    /// <summary>The 64K index copied to a managed array at open (the Speed profile's index held in memory), then as <see cref="PreCompare8"/>.</summary>
    IndexInMemory,

    /// <summary>A 20-bit prefix index (1M entries, 4 MiB per list; a format change, built in memory here), then as <see cref="PreCompare8"/>.</summary>
    Index20,

    /// <summary>A 24-bit prefix index (16M entries, 64 MiB per list; a format change, built in memory here), then a short scan.</summary>
    Index24,

    /// <summary>Each list in Eytzinger (breadth-first) order with no index (a format change: a second mapped file), a branchless descent.</summary>
    Eytzinger,
}

/// <summary>Opens the lookup alternatives over a data set; every one is an <see cref="IHashStore"/>, so <c>verify</c> checks it as a store.</summary>
internal static class LookupStores
{
    internal static readonly LookupMethod[] All = Enum.GetValues<LookupMethod>();

    internal static IHashStore Open(LookupMethod method, DataSet data) => method switch
    {
        LookupMethod.Baseline => new MemoryMappedStore(data.BinaryPath),
        LookupMethod.Eytzinger => new EytzingerLookup(data),
        _ => new MappedLookup(data.BinaryPath, method),
    };

    /// <summary>The extra bytes a method keeps beside the day file (indexes in managed memory, the Eytzinger file).</summary>
    internal static long ExtraBytes(LookupMethod method, DataSet data) => method switch
    {
        LookupMethod.IndexInMemory => 2L * BinaryDayFormat.IndexLength,
        LookupMethod.Index20 => 2L * ((1 << 20) + 1) * sizeof(uint),
        LookupMethod.Index24 => 2L * ((1 << 24) + 1) * sizeof(uint),
        LookupMethod.Eytzinger => data.ListBytes,
        _ => 0,
    };

    /// <summary>The first 8 bytes of a hash as a big-endian number: their order is the hashes' order.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe ulong Key(byte* hash) => BinaryPrimitives.ReverseEndianness(*(ulong*)hash);

    /// <summary>Bytes 8 to 63 of a hash against the same bytes of <paramref name="hash"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static unsafe int CompareRest(byte* stored, ReadOnlySpan<byte> hash)
        => new ReadOnlySpan<byte>(stored + 8, WhiteListFlatFileHash.Size - 8).SequenceCompareTo(hash.Slice(8));
}

/// <summary>A read-only mapping of a whole file and a pointer to its first byte (as the package's disk store maps a day).</summary>
internal sealed unsafe class MappedFile : IDisposable
{
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;

    internal MappedFile(string path)
    {
        Length = new FileInfo(path).Length;
        // codeql[cs/missed-using-statement] The mapping takes the stream over (leaveOpen: false): a using would dispose what the mapping owns; the finally block disposes it only when the mapping wasn't created.
        FileStream? stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try
        {
#if NET
            _map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
#else
            _map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, null, HandleInheritability.None, leaveOpen: false);
#endif
#pragma warning disable IDISP003 // The mapping owns the stream now (leaveOpen: false); null only keeps the finally block from disposing it.
            stream = null; // the mapping owns it now
#pragma warning restore IDISP003
        }
        finally
        {
            stream?.Dispose();
        }

        _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        byte* pointer = null;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
        Base = pointer + _view.PointerOffset;
    }

    internal byte* Base { get; }

    internal long Length { get; }

    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _map.Dispose();
    }
}

/// <summary>The alternatives that search the binary day file as it is (with or without its index, or with an index built beside it).</summary>
internal sealed unsafe class MappedLookup : IHashStore
{
    private readonly MappedFile _file;
    private readonly LookupMethod _method;
    private readonly ListView[] _lists;

    internal MappedLookup(string path, LookupMethod method, MappedWarmUp warmUp = MappedWarmUp.None)
    {
        _method = method;
        _file = new MappedFile(path);
        var day = DayFile.Open(path);
        switch (warmUp)
        {
            case MappedWarmUp.RandomHint:
                PageHints.Random(_file.Base, _file.Length);
                // The indexes and the masks are contiguous at the file's end.
                var indexes = day.IndexOffset(WhiteListFlatFileList.Active);
                WarmSum = PageHints.Touch(_file.Base + indexes, _file.Length - indexes);
                break;
            case MappedWarmUp.PrefetchAll:
                PageHints.Prefetch(_file.Base, _file.Length);
                WarmSum = PageHints.Touch(_file.Base, _file.Length);
                break;
        }

        _lists = [View(day, WhiteListFlatFileList.Active), View(day, WhiteListFlatFileList.Exempt)];
    }

    /// <summary>The sum of the bytes the warm-up touched (kept, so the reads aren't optimized away).</summary>
    internal long WarmSum { get; }

    public long SizeInBytes => _file.Length;

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        if (Contains(_lists[0], bytes))
            return WhiteListFlatFileList.Active;
        if (Contains(_lists[1], bytes))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose() => _file.Dispose();

    private bool Contains(ListView list, ReadOnlySpan<byte> hash)
    {
        var key = BinaryPrimitives.ReadUInt64BigEndian(hash);
        long start;
        long end;
        switch (_method)
        {
            case LookupMethod.InterpolationWholeList:
                return Interpolate(list.Hashes, 0, list.Count, 0, ulong.MaxValue, key, hash);
            case LookupMethod.IndexInMemory:
                Bucket(list.Managed!, (int)(key >> 48), out start, out end);
                return BinarySearch(list.Hashes, start, end, key, hash);
            case LookupMethod.Index20:
                Bucket(list.Managed!, (int)(key >> 44), out start, out end);
                return BinarySearch(list.Hashes, start, end, key, hash);
            case LookupMethod.Index24:
                Bucket(list.Managed!, (int)(key >> 40), out start, out end);
                return Scan(list.Hashes, start, end, key, hash);
            default:
                var prefix = (int)(key >> 48);
                var slots = (uint*)list.Index + prefix;
                start = slots[0];
                end = prefix == BinaryDayFormat.IndexEntries - 1 ? list.Count : slots[1];
                return _method switch
                {
                    LookupMethod.PreCompare8 => BinarySearch(list.Hashes, start, end, key, hash),
                    LookupMethod.Branchless => LowerBound(list.Hashes, start, end, key, hash),
                    LookupMethod.LibraryInterpolation => LibrarySearch(list.Hashes, start, end, (ulong)prefix << 48, ((ulong)prefix << 48) | 0xFFFF_FFFF_FFFF, key, hash),
                    LookupMethod.InterpolationInBucket => Interpolate(list.Hashes, start, end, (ulong)prefix << 48, ((ulong)prefix << 48) | 0xFFFF_FFFF_FFFF, key, hash),
                    _ => throw new InvalidOperationException(_method + " isn't a search of the mapped file."),
                };
        }
    }

    // A bucket of an index with one entry past its slots (the list's end).
    private static void Bucket(uint[] index, int slot, out long start, out long end)
    {
        start = index[slot];
        end = index[slot + 1];
    }

    // Binary search on the first 8 bytes, the other 56 only when they tie.
    private static bool BinarySearch(byte* hashes, long low, long end, ulong key, ReadOnlySpan<byte> hash)
    {
        var high = end - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var stored = hashes + (middle * WhiteListFlatFileHash.Size);
            var storedKey = LookupStores.Key(stored);
            var order = storedKey != key ? (storedKey < key ? -1 : 1) : LookupStores.CompareRest(stored, hash);
            if (order == 0)
                return true;
            if (order < 0)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return false;
    }

    // A lower bound on the first 8 bytes without a branch on the comparison, then the hashes with an equal first 8 bytes.
    private static bool LowerBound(byte* hashes, long start, long end, ulong key, ReadOnlySpan<byte> hash)
    {
        var length = end - start;
        if (length == 0)
            return false;

        var first = start;
        while (length > 1)
        {
            var half = length >> 1;
            first = LookupStores.Key(hashes + ((first + half) * WhiteListFlatFileHash.Size)) < key ? first + half : first;
            length -= half;
        }

        if (LookupStores.Key(hashes + (first * WhiteListFlatFileHash.Size)) < key)
            first++;
        return Scan(hashes, first, end, key, hash);
    }

    // Interpolation on the first 8 bytes while the range is wide, then a scan; lowKey and highKey bound the range's keys.
    private static bool Interpolate(byte* hashes, long low, long end, ulong lowKey, ulong highKey, ulong key, ReadOnlySpan<byte> hash)
    {
        var high = end - 1;
        while (high - low > 8)
        {
            if (key < lowKey || key > highKey)
                return false;
            var fraction = (key - lowKey) / ((double)(highKey - lowKey) + 1);
            var position = low + (long)(fraction * (high - low + 1));
            if (position > high)
                position = high;
            var storedKey = LookupStores.Key(hashes + (position * WhiteListFlatFileHash.Size));
            if (storedKey < key)
            {
                low = position + 1;
                lowKey = storedKey;
            }
            else if (storedKey > key)
            {
                high = position - 1;
                highKey = storedKey;
            }
            else
            {
                // An equal first 8 bytes: step back to the first of them, then scan.
                while (position > low && LookupStores.Key(hashes + ((position - 1) * WhiteListFlatFileHash.Size)) == key)
                    position--;
                return Scan(hashes, position, end, key, hash);
            }
        }

        return Scan(hashes, low, high + 1, key, hash);
    }

    // The package's search over the bucket's bytes, then the hashes with the key.
    private static bool LibrarySearch(byte* hashes, long start, long end, ulong lowKey, ulong highKey, ulong key, ReadOnlySpan<byte> hash)
    {
        var count = (int)(end - start);
        var bucket = new ReadOnlySpan<byte>(hashes + (start * WhiteListFlatFileHash.Size), count * WhiteListFlatFileHash.Size);
        for (var i = InterpolationSearch.LowerBound(default(BucketKeys), bucket, count, lowKey, highKey, key); i < count; i++)
        {
            var stored = hashes + ((start + i) * WhiteListFlatFileHash.Size);
            if (LookupStores.Key(stored) != key)
                return false;
            if (LookupStores.CompareRest(stored, hash) == 0)
                return true;
        }

        return false;
    }

    // A short scan from `from`: stops at the first key above the hash's.
    private static bool Scan(byte* hashes, long from, long end, ulong key, ReadOnlySpan<byte> hash)
    {
        for (var i = from; i < end; i++)
        {
            var stored = hashes + (i * WhiteListFlatFileHash.Size);
            var storedKey = LookupStores.Key(stored);
            if (storedKey > key)
                return false;
            if (storedKey == key && LookupStores.CompareRest(stored, hash) == 0)
                return true;
        }

        return false;
    }

    private ListView View(DayFile day, WhiteListFlatFileList list)
    {
        var hashes = _file.Base + day.ListOffset(list);
        var count = day.Count(list);
        var index = _file.Base + day.IndexOffset(list);
        var managed = _method switch
        {
            LookupMethod.IndexInMemory => CopyIndex(index, count),
            LookupMethod.Index20 => BuildIndex(hashes, count, 20),
            LookupMethod.Index24 => BuildIndex(hashes, count, 24),
            _ => null,
        };
        return new ListView(hashes, count, index, managed);
    }

    // The file's 64K index with one more entry, the list's end, so every bucket ends at the next entry.
    private static uint[] CopyIndex(byte* index, long count)
    {
        var copy = new uint[BinaryDayFormat.IndexEntries + 1];
        for (var i = 0; i < BinaryDayFormat.IndexEntries; i++)
            copy[i] = BinaryPrimitives.ReadUInt32LittleEndian(new ReadOnlySpan<byte>(index + (i * sizeof(uint)), sizeof(uint)));
        copy[BinaryDayFormat.IndexEntries] = (uint)count;
        return copy;
    }

    // For each prefix of `bits` bits, the position of the first hash with that prefix or a greater one, and the list's end last.
    private static uint[] BuildIndex(byte* hashes, long count, int bits)
    {
        var index = new uint[(1 << bits) + 1];
        var shift = 64 - bits;
        long position = 0;
        for (var slot = 0; slot < (1 << bits); slot++)
        {
            while (position < count && (int)(LookupStores.Key(hashes + (position * WhiteListFlatFileHash.Size)) >> shift) < slot)
                position++;
            index[slot] = (uint)position;
        }

        index[1 << bits] = (uint)count;
        return index;
    }

    private readonly struct ListView(byte* hashes, long count, byte* index, uint[]? managed)
    {
        internal byte* Hashes { get; } = hashes;

        internal long Count { get; } = count;

        internal byte* Index { get; } = index;

        internal uint[]? Managed { get; } = managed;
    }
}

/// <summary>
/// Each list in Eytzinger order (#464; a format change): the hash at 1-based position <c>k</c> has its children at <c>2k</c> and
/// <c>2k + 1</c>, so a search walks down from the root through a branchless step per level and finishes on the lower bound. The image
/// (<c>day-eytzinger.bin</c>: the active list, then the exempt list, no header and no index) is built once in the data set's
/// <c>alternatives</c> folder and mapped.
/// </summary>
internal sealed unsafe class EytzingerLookup : IHashStore
{
    private readonly MappedFile _file;
    private readonly byte* _active;
    private readonly long _activeCount;
    private readonly byte* _exempt;
    private readonly long _exemptCount;

    internal EytzingerLookup(DataSet data)
    {
        var day = DayFile.Open(data.BinaryPath);
        var path = ImagePath(data);
        if (!File.Exists(path) || new FileInfo(path).Length != data.ListBytes || File.GetLastWriteTimeUtc(path) < File.GetLastWriteTimeUtc(data.BinaryPath))
            Build(day, path);
        _file = new MappedFile(path);
        _activeCount = day.ActiveCount;
        _exemptCount = day.ExemptCount;
        _active = _file.Base;
        _exempt = _file.Base + (day.ActiveCount * WhiteListFlatFileHash.Size);
    }

    public long SizeInBytes => _file.Length;

    internal static string ImagePath(DataSet data) => Path.Join(data.Directory, "alternatives", "day-eytzinger.bin");

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var key = BinaryPrimitives.ReadUInt64BigEndian(bytes);
        if (Contains(_active, _activeCount, key, bytes))
            return WhiteListFlatFileList.Active;
        if (Contains(_exempt, _exemptCount, key, bytes))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose() => _file.Dispose();

    private static bool Contains(byte* list, long count, ulong key, ReadOnlySpan<byte> hash)
    {
        long k = 1;
        while (k <= count)
        {
#if NET
            // The four grandchildren are two pairs of adjacent lines: fetch them while this level compares.
            if (Sse.IsSupported && (4 * k) + 2 <= count)
            {
                Sse.Prefetch0(list + (((4 * k) - 1) * WhiteListFlatFileHash.Size));
                Sse.Prefetch0(list + (((4 * k) + 1) * WhiteListFlatFileHash.Size));
            }
#endif
            var stored = list + ((k - 1) * WhiteListFlatFileHash.Size);
            var storedKey = LookupStores.Key(stored);
            var less = storedKey < key || (storedKey == key && LookupStores.CompareRest(stored, hash) < 0);
            k = (2 * k) + (less ? 1 : 0);
        }

        // Undo the right turns after the last left turn: the lower bound, or 0 when every hash is smaller.
        k >>= TrailingOnes(k) + 1;
        if (k == 0)
            return false;
        var found = list + ((k - 1) * WhiteListFlatFileHash.Size);
        return LookupStores.Key(found) == key && LookupStores.CompareRest(found, hash) == 0;
    }

    private static int TrailingOnes(long value)
    {
#if NET
        return BitOperations.TrailingZeroCount(~(ulong)value);
#else
        var count = 0;
        while ((value & 1) != 0)
        {
            value >>= 1;
            count++;
        }

        return count;
#endif
    }

    private static void Build(DayFile day, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            foreach (var sorted in new[] { WhiteListFlatFileList.Active, WhiteListFlatFileList.Exempt }.Select(list => day.ReadListBytes(list)))
            {
                var count = sorted.Length / WhiteListFlatFileHash.Size;
                var ordered = new byte[sorted.Length];
                long next = 0;
                Fill(sorted, ordered, ref next, 1, count);
                output.Write(ordered, 0, ordered.Length);
            }
        }

        File.Delete(path);
        File.Move(temporary, path);
    }

    // In-order walk of the implicit tree: the sorted hashes in order land at their Eytzinger positions.
    private static void Fill(byte[] sorted, byte[] ordered, ref long next, long k, long count)
    {
        if (k > count)
            return;
        Fill(sorted, ordered, ref next, 2 * k, count);
        Buffer.BlockCopy(sorted, (int)(next * WhiteListFlatFileHash.Size), ordered, (int)((k - 1) * WhiteListFlatFileHash.Size), WhiteListFlatFileHash.Size);
        next++;
        Fill(sorted, ordered, ref next, (2 * k) + 1, count);
    }
}

/// <summary>The keys of a bucket's bytes for the package's <see cref="InterpolationSearch"/>: each hash's first 8 bytes, big-endian.</summary>
internal readonly struct BucketKeys : IHashKeys<byte>
{
    public ulong KeyAt(ReadOnlySpan<byte> items, int index) => BinaryPrimitives.ReadUInt64BigEndian(items.Slice(index * WhiteListFlatFileHash.Size));
}
