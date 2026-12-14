namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Bounds on what a day may hold (the design of #321): far above today's file (3.3 million active hashes, 5,000 rounds, 1,508 masks,
/// a 502 MB JSON), and low enough that a damaged or hostile file can't make the library allocate or write without limit.
/// </summary>
internal static class FlatFileLimits
{
    /// <summary>At most 2^26 (67,108,864) hashes in each list, 4 GiB of hashes.</summary>
    internal const long MaxListCount = 1L << 26;

    internal const int MinTransformationCount = 1;
    internal const int MaxTransformationCount = 100_000;
    internal const int MaxMaskCount = 10_000;

    /// <summary>The ministry's JSON: at most 2 GiB.</summary>
    internal const long MaxJsonLength = 2L << 30;

    /// <summary>The ministry's 7z archive: at most 1 GiB (249 MB on 20.11.2026).</summary>
    internal const long MaxArchiveLength = 1L << 30;

    /// <summary>The longest valid binary day file: the header, two full lists, both indexes and the most masks.</summary>
    internal static readonly long MaxBinaryLength = new BinaryDayLayout(MaxListCount, MaxListCount, MaxMaskCount).FileLength;

    /// <summary>The archive's <c>.sha512sum</c> entry: at most 1 KiB (one line of 128 hex digits and the JSON's name).</summary>
    internal const int MaxChecksumLength = 1024;
}
