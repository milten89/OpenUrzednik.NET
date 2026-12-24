using OpenUrzednik.Benchmarks.Alternatives.Archive;
using OpenUrzednik.Benchmarks.Alternatives.Lookup;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Profiles;

/// <summary>The lookup store of each profile (#464, step 10), with ADR-0027's disk store as the baseline.</summary>
public enum ProfileStore
{
    /// <summary>ADR-0027's disk store as the benchmarks have it: the mapped day file, the 64K index, a binary search.</summary>
    Baseline,

    /// <summary>Memory: no mapping; <c>RandomAccess</c> reads of one bucket into a small buffer, the indexes (512 KiB) in memory.</summary>
    MemoryRandomAccess,

    /// <summary>Balanced: the mapped day file, interpolation in the bucket (step 3's best search without a format change), no hint.</summary>
    BalancedMapped,

    /// <summary>Balanced with #461's hint: random access for the mapping, the indexes and masks touched at open.</summary>
    BalancedMappedHint,

    /// <summary>Speed: the mapped day file read in at open (prefetch), the index held in a managed array.</summary>
    SpeedMappedPrefetch,

    /// <summary>Speed: both lists loaded into managed arrays (no mapping).</summary>
    SpeedManagedArray,
}

/// <summary>The refresh (7z → binary day file) of each profile (#464, step 10).</summary>
public enum RefreshProfile
{
    /// <summary>Balanced, today: the package's <c>ArchiveDecoder</c> (SharpCompress's archive API, 64 KiB JSON buffer, SHA-512 inline).</summary>
    Balanced,

    /// <summary>Memory: the same single-threaded stream with small buffers (16 KiB archive and JSON buffers).</summary>
    Memory,

    /// <summary>
    /// Speed: LZMA2 straight over the packed stream on its own thread, a bounded pipeline (8 × 1 MiB), SHA-512 on its own thread, the
    /// scanner with SIMD hex (256 KiB), and the day file behind a write-behind queue (4 × 1 MiB).
    /// </summary>
    Speed,
}

/// <summary>Opens each profile's store and runs each profile's refresh.</summary>
internal static class Profiles
{
    internal static readonly ProfileStore[] Stores = Compat.EnumValues<ProfileStore>();

    internal static readonly RefreshProfile[] Refreshes = Compat.EnumValues<RefreshProfile>();

    internal static IHashStore Open(ProfileStore store, DataSet data) => store switch
    {
        ProfileStore.Baseline => new MemoryMappedStore(data.BinaryPath),
        ProfileStore.MemoryRandomAccess => new RandomAccessStore(data.BinaryPath, uncached: false),
        ProfileStore.BalancedMapped => new MappedLookup(data.BinaryPath, LookupMethod.InterpolationInBucket),
        ProfileStore.BalancedMappedHint => new MappedLookup(data.BinaryPath, LookupMethod.InterpolationInBucket, MappedWarmUp.RandomHint),
        ProfileStore.SpeedMappedPrefetch => new MappedLookup(data.BinaryPath, LookupMethod.IndexInMemory, MappedWarmUp.PrefetchAll),
        _ => HashStores.Open(StoreKind.ManagedArray, data),
    };

    internal static RefreshOptions? Options(RefreshProfile profile) => profile switch
    {
        RefreshProfile.Memory => new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Inline, DecoderBuffer: 16 * 1024, ArchiveBuffer: 16 * 1024),
        RefreshProfile.Speed => new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Thread, Pipelined: true, BlockLength: 1 << 20, Depth: 8,
            DecoderBuffer: 256 * 1024, Scanner: true, WriteBehind: true, ArchiveBuffer: 1 << 20),
        _ => null,
    };

    internal static Task<OpenUrzednikResult<BinaryDayInfo>> RefreshAsync(RefreshProfile profile, DataSet data, string outputPath, string workDirectory)
        => Options(profile) is { } options
            ? ArchiveRefresh.RunAsync(data.ArchivePath, outputPath, data.Day, options, workDirectory)
            : ArchiveReading.StreamAsync(data.ArchivePath, outputPath, data.Day);
}
