using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// The disk store ADR-0027 chose by default: the binary day file memory-mapped (read-only, one view of the whole file), the prefix
/// indexes and buckets read through spans over the view's pointer, no copy and no managed allocation per day. The page cache keeps
/// the pages in use and shares them between processes.
/// </summary>
internal sealed unsafe class MemoryMappedStore : IHashStore
{
    private readonly DayFile _day;
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly byte* _base;
    private readonly long _length;

    internal MemoryMappedStore(string path)
    {
        _day = DayFile.Open(path);
        _length = new FileInfo(path).Length;
        // Its own read-only stream that lets other processes read and map the file too: .NET Framework's CreateFromFile(path, …)
        // opens it without sharing, so a second process couldn't map the day.
        // The map owns the stream (leaveOpen: false) and disposes it with itself.
        using var guard = new DisposeGuard<FileStream>(OpenShared(path));
#if NET
        _map = MemoryMappedFile.CreateFromFile(guard.Value, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
#else
        _map = MemoryMappedFile.CreateFromFile(guard.Value, null, 0, MemoryMappedFileAccess.Read, null, HandleInheritability.None, leaveOpen: false);
#endif
        guard.Release();
        _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        byte* pointer = null;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
        _base = pointer + _view.PointerOffset;
    }

    public long SizeInBytes => _length;

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = HashStores.Prefix(bytes);
        if (Search(WhiteListFlatFileList.Active, prefix, bytes))
            return WhiteListFlatFileList.Active;
        if (Search(WhiteListFlatFileList.Exempt, prefix, bytes))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    /// <summary>Reads every page of the mapping once, so the whole day is in the process's working set (the readers scenario's --prefault).</summary>
    internal long Prefault()
    {
        long sum = 0;
        for (long offset = 0; offset < _length; offset += 4096)
            sum += _base[offset];
        return sum;
    }

    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _map.Dispose();
    }

    private bool Search(WhiteListFlatFileList list, int prefix, ReadOnlySpan<byte> hash)
    {
        // The last slot's bucket ends with the list: its next slot would be past the index.
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        var index = new ReadOnlySpan<byte>(_base + _day.IndexOffset(list) + (prefix * sizeof(uint)), (last ? 1 : 2) * sizeof(uint));
        long start = BinaryPrimitives.ReadUInt32LittleEndian(index);
        var end = last ? _day.Count(list) : BinaryPrimitives.ReadUInt32LittleEndian(index.Slice(sizeof(uint)));
        var length = (int)((end - start) * WhiteListFlatFileHash.Size);
        if (length == 0)
            return false;

        var bucket = new ReadOnlySpan<byte>(_base + _day.ListOffset(list) + (start * WhiteListFlatFileHash.Size), length);
        return HashStores.BucketContains(bucket, hash);
    }

    private static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
}
