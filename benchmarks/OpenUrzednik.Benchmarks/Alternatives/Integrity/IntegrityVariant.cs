using System.Globalization;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>When a variant of #505 checks a stored day file.</summary>
public enum IntegrityMode
{
    /// <summary>The package's <c>WhiteListFlatFileDiskStore</c> as it is: the whole file checked (SHA-256, the order, the indexes) on the first lookup.</summary>
    Library,

    /// <summary>Today's check after #486, prototyped: the whole file's XXH128, the order and the indexes, through the mapping, at open.</summary>
    FullXxh128,

    /// <summary>The header and the length only (no protection): the lower bound of every variant.</summary>
    Unchecked,

    /// <summary>The block table at open; a block's checksum the first time a lookup touches the block, remembered in a bitmap.</summary>
    Lazy,

    /// <summary>The block table at open; every touched block's checksum on every lookup (no bitmap).</summary>
    EveryTouch,

    /// <summary>The block table and every block at open: format 2's full check (what detecting damage in an untouched block costs).</summary>
    FullBlocks,
}

/// <summary>Where the block table of a variant lives.</summary>
public enum TablePlacement
{
    /// <summary>No table (<see cref="IntegrityMode.Library"/>, <see cref="IntegrityMode.FullXxh128"/>, <see cref="IntegrityMode.Unchecked"/>).</summary>
    None,

    /// <summary>In the day file, after the data (format 2, candidate 1); its checksum is the header's.</summary>
    InFile,

    /// <summary>In the day file, with a level 0 that checks each 4 KiB page of the table on its first use (a Merkle tree of fan-out 512).</summary>
    TwoLevel,

    /// <summary>In a sidecar file beside an unchanged format-1 day file (candidate 2).</summary>
    Sidecar,
}

/// <summary>
/// One variant of #505: the mode, the table's place, the block size and the checksum. Its name (<c>InFile-4k-xxh3-Lazy</c>) is what the
/// scenario's child processes get on their command line.
/// </summary>
internal sealed class IntegrityVariant
{
    internal IntegrityVariant(IntegrityMode mode, TablePlacement placement = TablePlacement.None, int blockSize = 0, BlockHash hash = BlockHash.XxHash3)
    {
        Mode = mode;
        Placement = placement;
        BlockSize = blockSize;
        Hash = hash;
    }

    internal IntegrityMode Mode { get; }

    internal TablePlacement Placement { get; }

    internal int BlockSize { get; }

    internal BlockHash Hash { get; }

    internal bool HasTable => Placement != TablePlacement.None;

    internal string Name => HasTable
        ? string.Join("-", Placement, IntegrityImages.Kib(BlockSize), BlockHashes.Name(Hash), Mode)
        : Mode.ToString();

    /// <summary>The variants of the <c>integrity</c> scenario: every first-lookup cost the issue asks for.</summary>
    internal static IReadOnlyList<IntegrityVariant> ScenarioVariants { get; } =
    [
        new(IntegrityMode.Library),
        new(IntegrityMode.FullXxh128),
        new(IntegrityMode.Unchecked),
        new(IntegrityMode.Lazy, TablePlacement.InFile, 4096),
        new(IntegrityMode.Lazy, TablePlacement.InFile, 16384),
        new(IntegrityMode.Lazy, TablePlacement.InFile, 65536),
        new(IntegrityMode.Lazy, TablePlacement.TwoLevel, 4096),
        new(IntegrityMode.Lazy, TablePlacement.Sidecar, 4096),
        new(IntegrityMode.Lazy, TablePlacement.Sidecar, 16384),
        new(IntegrityMode.Lazy, TablePlacement.Sidecar, 65536),
        new(IntegrityMode.FullBlocks, TablePlacement.InFile, 65536),
    ];

    internal static IntegrityVariant Parse(string name)
    {
        var parts = name.Split('-');
        if (parts.Length == 1)
            return new IntegrityVariant(Enum.Parse<IntegrityMode>(parts[0]));
        if (parts.Length != 4 || parts[1].Length < 2 || parts[1][parts[1].Length - 1] != 'k')
            throw new Infrastructure.UsageException("Unknown integrity variant '" + name + "'.");
        var hash = Enum.GetValues<BlockHash>().Single(value => string.Equals(BlockHashes.Name(value), parts[2], StringComparison.Ordinal));
        var kib = int.Parse(parts[1].TrimEnd('k'), NumberStyles.None, CultureInfo.InvariantCulture);
        return new IntegrityVariant(Enum.Parse<IntegrityMode>(parts[3]), Enum.Parse<TablePlacement>(parts[0]), kib * 1024, hash);
    }

    /// <summary>The day file the variant maps: a format-2 file, or the data set's <c>day.bin</c>.</summary>
    internal string DayPath(DataSet data) => Placement is TablePlacement.InFile or TablePlacement.TwoLevel
        ? IntegrityImages.InFilePath(data, BlockSize, Hash, Placement == TablePlacement.TwoLevel)
        : Mode == IntegrityMode.Library ? IntegrityImages.HotDayPath(IntegrityImages.HotDirectory(data), data.Day) : data.BinaryPath;

    /// <summary>The sidecar the variant reads, if any.</summary>
    internal string? SidecarPath(DataSet data) => Placement == TablePlacement.Sidecar ? IntegrityImages.SidecarPath(data, BlockSize, Hash) : null;

    /// <summary>Builds the variant's files if needed and opens it over them (the library's store over its hot directory).</summary>
    internal IHashStore Open(DataSet data)
    {
        IntegrityImages.Ensure(data, this);
        return Mode == IntegrityMode.Library
            ? LibraryHotStore.Open(IntegrityImages.HotDirectory(data), data.Day)
            : IntegrityStore.Open(this, DayPath(data), SidecarPath(data), data);
    }

    public override string ToString() => Name;
}
