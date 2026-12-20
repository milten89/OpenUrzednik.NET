using System.Buffers.Binary;
#if NET
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;
#endif

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// The disk store read with file reads: both prefix indexes are read once (256 KB each, as a store keeps them), then a lookup reads
/// one bucket of each list it searches (about 51 hashes, 3.3 KB, in today's active list) with one positioned read, and searches it in
/// memory. <c>RandomAccess.Read</c> on .NET; a seek and a read of an unbuffered <see cref="FileStream"/> on .NET Framework.
/// </summary>
/// <remarks>
/// The uncached variant (the cold-cache scenario, Windows and .NET only) opens the file with <c>FILE_FLAG_NO_BUFFERING</c>: every read
/// goes to the disk, so it must be sector-aligned in offset, length and buffer address; it reads the aligned 4 KiB pages around each
/// bucket into an aligned native buffer. It only approximates a cold cache: the disk's own cache still answers.
/// </remarks>
internal sealed unsafe class RandomAccessStore : IHashStore
{
    private const int Alignment = 4096;

    private readonly DayFile _day;
    private readonly uint[] _activeIndex;
    private readonly uint[] _exemptIndex;
    private readonly byte[] _buffer;
#if NET
    private const FileOptions NoBuffering = (FileOptions)0x20000000;

    private readonly SafeFileHandle _handle;
    private readonly bool _uncached;
    private readonly byte* _aligned;
#else
    private readonly FileStream _file;
#endif

    internal RandomAccessStore(string path, bool uncached)
    {
        _day = DayFile.Open(path);
#if NET
        if (uncached && !OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The uncached RandomAccess store needs Windows (FILE_FLAG_NO_BUFFERING); on Linux drop the page cache instead (--drop-caches).");
        _uncached = uncached;
        _handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            FileOptions.RandomAccess | (uncached ? NoBuffering : FileOptions.None));
#else
        if (uncached)
            throw new PlatformNotSupportedException("The uncached RandomAccess store needs .NET (RandomAccess with an aligned native buffer).");
        _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.RandomAccess);
#endif
        // The indexes are read in pages through the lookups' own read path, then the buffers grow to the largest bucket.
        _buffer = new byte[Alignment];
#if NET
        if (uncached)
            _aligned = (byte*)NativeMemory.AlignedAlloc(3 * Alignment, Alignment);
#endif
        var maxBucket = 0L;
        var indexBytes = new byte[BinaryDayFormat.IndexLength];
        _activeIndex = ReadIndex(WhiteListFlatFileList.Active, indexBytes, ref maxBucket);
        _exemptIndex = ReadIndex(WhiteListFlatFileList.Exempt, indexBytes, ref maxBucket);
        _buffer = new byte[Math.Max(Alignment, maxBucket * WhiteListFlatFileHash.Size)];
#if NET
        if (uncached)
        {
            NativeMemory.AlignedFree(_aligned);
            _aligned = (byte*)NativeMemory.AlignedAlloc((nuint)AlignUp(_buffer.Length + (2 * Alignment)), Alignment);
        }
#endif
    }

    public long SizeInBytes => new FileInfo(_day.Path).Length;

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = HashStores.Prefix(bytes);
        if (Search(WhiteListFlatFileList.Active, _activeIndex, prefix, bytes))
            return WhiteListFlatFileList.Active;
        if (Search(WhiteListFlatFileList.Exempt, _exemptIndex, prefix, bytes))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    // No batch read: the candidates' buckets are spread over the file, so one read each is all a batch could do.
    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose()
    {
#if NET
        _handle.Dispose();
        if (_aligned is not null)
            NativeMemory.AlignedFree(_aligned);
#else
        _file.Dispose();
#endif
    }

    private static long AlignDown(long value) => value & ~(long)(Alignment - 1);

    private static int AlignUp(int value) => (value + Alignment - 1) & ~(Alignment - 1);

    private bool Search(WhiteListFlatFileList list, uint[] index, int prefix, ReadOnlySpan<byte> hash)
    {
        long start = index[prefix];
        var end = prefix == BinaryDayFormat.IndexEntries - 1 ? _day.Count(list) : index[prefix + 1];
        var length = (int)((end - start) * WhiteListFlatFileHash.Size);
        if (length == 0)
            return false;

        return HashStores.BucketContains(Read(_day.ListOffset(list) + (start * WhiteListFlatFileHash.Size), length), hash);
    }

    private uint[] ReadIndex(WhiteListFlatFileList list, byte[] bytes, ref long maxBucket)
    {
        for (var done = 0; done < bytes.Length; done += Alignment)
            Read(_day.IndexOffset(list) + done, Alignment).CopyTo(bytes.AsSpan(done));

        var index = new uint[BinaryDayFormat.IndexEntries];
        for (var i = 0; i < index.Length; i++)
            index[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)));

        var count = _day.Count(list);
        for (var i = 0; i < index.Length; i++)
        {
            var end = i == index.Length - 1 ? count : index[i + 1];
            maxBucket = Math.Max(maxBucket, end - index[i]);
        }

        return index;
    }

    // The bytes [offset, offset + length) of the file, in a buffer of the store that the next read overwrites.
    private ReadOnlySpan<byte> Read(long offset, int length)
    {
#if NET
        if (_uncached)
        {
            var alignedStart = AlignDown(offset);
            var skip = (int)(offset - alignedStart);
            var span = new Span<byte>(_aligned, AlignUp(skip + length));
            // The last page of the file may be short: the read returns what is there, which covers the range.
            if (RandomAccess.Read(_handle, span, alignedStart) < skip + length)
                throw new EndOfStreamException("The day file ends early.");
            return span.Slice(skip, length);
        }

        var destination = _buffer.AsSpan(0, length);
        var done = 0;
        while (done < length)
        {
            var read = RandomAccess.Read(_handle, destination.Slice(done), offset + done);
            if (read == 0)
                throw new EndOfStreamException("The day file ends early.");
            done += read;
        }

        return destination;
#else
        _file.Position = offset;
        DayFile.ReadExactly(_file, _buffer, length);
        return _buffer.AsSpan(0, length);
#endif
    }
}
