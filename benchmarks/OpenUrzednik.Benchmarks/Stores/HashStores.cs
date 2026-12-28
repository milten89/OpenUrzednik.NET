using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>Opens the prototype stores over a prepared data set, and the shared parts of their lookups.</summary>
internal static class HashStores
{
    internal static readonly StoreKind[] All = [StoreKind.RandomAccess, StoreKind.MemoryMapped, StoreKind.ManagedArray, StoreKind.Sqlite];

    /// <summary>
    /// Opens a store of <paramref name="kind"/> over <paramref name="data"/>'s image of it; <paramref name="uncached"/> (RandomAccess only)
    /// opens the file without the OS cache (Windows, .NET; the cold-cache scenario).
    /// </summary>
    internal static IHashStore Open(StoreKind kind, DataSet data, bool uncached = false) => kind switch
    {
        StoreKind.RandomAccess => new RandomAccessStore(data.BinaryPath, uncached),
        StoreKind.MemoryMapped => new MemoryMappedStore(data.BinaryPath),
        StoreKind.ManagedArray => ManagedArrayStore.Load(data.BinaryPath),
        StoreKind.Sqlite => new SqliteStore(data.SqlitePath),
        StoreKind.LibraryDisk or StoreKind.LibraryMemory or StoreKind.LibraryDiskRandomAccess => LibraryStore.Load(kind, data),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown store."),
    };

    internal static StoreKind Parse(string text)
    {
        foreach (var kind in All)
        {
            if (string.Equals(kind.ToString(), text, StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        throw new Infrastructure.UsageException($"Unknown store '{text}': one of {string.Join(", ", All)}, or all.");
    }

    internal static StoreKind[] ParseList(string text) => string.Equals(text, "all", StringComparison.OrdinalIgnoreCase) ? All : [Parse(text)];

    /// <summary>The 16-bit prefix of a hash, the slot of the prefix index.</summary>
    internal static int Prefix(ReadOnlySpan<byte> hash) => (hash[0] << 8) | hash[1];

    /// <summary>Binary search for <paramref name="hash"/> among <paramref name="bucket"/>'s 64-byte hashes, sorted by their bytes.</summary>
    internal static bool BucketContains(ReadOnlySpan<byte> bucket, ReadOnlySpan<byte> hash)
    {
        var low = 0;
        var high = (bucket.Length / WhiteListFlatFileHash.Size) - 1;
        while (low <= high)
        {
            var middle = low + ((high - low) >> 1);
            var order = bucket.Slice(middle * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size).SequenceCompareTo(hash);
            if (order == 0)
                return true;
            if (order < 0)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return false;
    }

    /// <summary><see cref="IHashStore.FindFirst"/> as one <see cref="IHashStore.Find"/> per candidate, for stores without a batch.</summary>
    internal static int FindFirstOneByOne(IHashStore store, ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
    {
        for (var i = 0; i < candidates.Length; i++)
        {
            list = store.Find(candidates[i]);
            if (list != WhiteListFlatFileList.None)
                return i;
        }

        list = WhiteListFlatFileList.None;
        return -1;
    }
}
