using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// The in-memory store, the upper bound: both lists loaded through the package's reader into <see cref="WhiteListFlatFileHash"/>
/// arrays on the managed heap (about 236 MB a day), with the file's prefix indexes; a lookup is a binary search of one bucket with the
/// struct's <see cref="WhiteListFlatFileHash.CompareTo"/>.
/// </summary>
internal sealed class ManagedArrayStore : IHashStore
{
    private readonly WhiteListFlatFileHash[] _active;
    private readonly WhiteListFlatFileHash[] _exempt;
    private readonly uint[] _activeIndex;
    private readonly uint[] _exemptIndex;

    private ManagedArrayStore(WhiteListFlatFileHash[] active, WhiteListFlatFileHash[] exempt, uint[] activeIndex, uint[] exemptIndex)
    {
        _active = active;
        _exempt = exempt;
        _activeIndex = activeIndex;
        _exemptIndex = exemptIndex;
    }

    public long SizeInBytes => ((long)(_active.Length + _exempt.Length) * WhiteListFlatFileHash.Size) + (2L * BinaryDayFormat.IndexLength);

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The loaded store is returned to the caller, who owns it; the flagged object is the load's Task, which needs no disposal.")]
    internal static ManagedArrayStore Load(string path) => LoadAsync(path).GetAwaiter().GetResult();

    /// <summary>The import of this store: both lists through the package's reader, and the indexes from the file.</summary>
    internal static async Task<ManagedArrayStore> LoadAsync(string path)
    {
        var day = DayFile.Open(path);
        var active = await day.ReadHashesAsync(WhiteListFlatFileList.Active).ConfigureAwait(false);
        var exempt = await day.ReadHashesAsync(WhiteListFlatFileList.Exempt).ConfigureAwait(false);
        return new ManagedArrayStore(active, exempt, ReadIndex(day, WhiteListFlatFileList.Active), ReadIndex(day, WhiteListFlatFileList.Exempt));
    }

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = HashStores.Prefix(bytes);
        if (Search(_active, _activeIndex, prefix, hash))
            return WhiteListFlatFileList.Active;
        if (Search(_exempt, _exemptIndex, prefix, hash))
            return WhiteListFlatFileList.Exempt;
        return WhiteListFlatFileList.None;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
        => HashStores.FindFirstOneByOne(this, candidates, out list);

    public void Dispose()
    {
        // Managed memory only: the garbage collector takes the arrays.
    }

    private static bool Search(WhiteListFlatFileHash[] list, uint[] index, int prefix, in WhiteListFlatFileHash hash)
    {
        var low = (int)index[prefix];
        var high = (prefix == BinaryDayFormat.IndexEntries - 1 ? list.Length : (int)index[prefix + 1]) - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var order = list[middle].CompareTo(hash);
            if (order == 0)
                return true;
            if (order < 0)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return false;
    }

    private static uint[] ReadIndex(DayFile day, WhiteListFlatFileList list)
    {
        var bytes = new byte[BinaryDayFormat.IndexLength];
        using (var file = new FileStream(day.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            file.Position = day.IndexOffset(list);
            DayFile.ReadExactly(file, bytes, bytes.Length);
        }

        var index = new uint[BinaryDayFormat.IndexEntries];
        for (var i = 0; i < index.Length; i++)
            index[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i * sizeof(uint)));
        return index;
    }
}
