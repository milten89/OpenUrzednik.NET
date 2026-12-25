namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// The binary day file, version 1 (ADR-0027): a little-endian header of <see cref="HeaderLength"/> bytes, then the active list, the
/// exempt list (64 bytes per hash, sorted), one prefix index per list (<see cref="IndexEntries"/> little-endian <see cref="uint"/>
/// bucket starts) and the masks (<see cref="MaskLength"/> ASCII bytes each).
/// </summary>
/// <remarks>
/// The layout, in the style of an RFC packet diagram (byte offsets, little-endian):
/// <code>
/// Header (HeaderLength = 4096 bytes)
///
///  Offset  0       1       2       3       4       5       6       7
///        +-------+-------+-------+-------+-------+-------+-------+-------+
///      0 |  89      4F      55      57      4C      46      0D      0A   |  magic "\x89OUWLF\r\n"
///        +-------------------------------+-------------------------------+
///      8 |         version (u32)         |      header length (u32)      |
///        +-------------------------------+-------------------------------+
///     16 |     date (i32, yyyymmdd)      |         rounds (i32)          |
///        +-------------------------------+-------------------------------+
///     24 |                       active count (i64)                      |
///        +---------------------------------------------------------------+
///     32 |                       exempt count (i64)                      |
///        +-------------------------------+-------------------------------+
///     40 |        mask count (i32)       |       mask length (i32)       |
///        +-------------------------------+-------------------------------+
///     48 |                    active list offset (i64)                   |
///     56 |                    exempt list offset (i64)                   |
///     64 |                   active index offset (i64)                   |
///     72 |                   exempt index offset (i64)                   |
///     80 |                       masks offset (i64)                      |
///     88 |                       file length (i64)                       |
///        +---------------------------------------------------------------+
///     96 |                                                               |
///    ... |   SHA-256 of bytes [4096, end) followed by bytes [0, 96)      |
///    120 |                                                               |
///        +---------------------------------------------------------------+
///    128 |                  reserved, zero up to 4096                    |
///        +---------------------------------------------------------------+
///
/// File (the sections follow each other with no padding)
///
///        +---------------------------------------------+ 0
///        | header                         4096 B       |
///        +---------------------------------------------+ 4096
///        | active list    active count x 64 B, sorted  |
///        +---------------------------------------------+ exempt list offset
///        | exempt list    exempt count x 64 B, sorted  |
///        +---------------------------------------------+ active index offset
///        | active index   65536 x u32 (256 KiB)        |  entry p = position of the first hash
///        +---------------------------------------------+  whose 16-bit prefix is >= p
///        | exempt index   65536 x u32 (256 KiB)        |
///        +---------------------------------------------+ masks offset
///        | masks          mask count x 26 B ASCII      |
///        +---------------------------------------------+ file length
/// </code>
/// </remarks>
internal static class BinaryDayFormat
{
    /// <summary>The extension of a binary day file, in the store and in the download client's work directory.</summary>
    internal const string FileExtension = ".bin";

    internal const int HeaderLength = 4096;

    /// <summary>The active list starts right after the header.</summary>
    internal const int ActiveListOffset = HeaderLength;

    internal const uint Version = 1;
    internal const int MaskLength = 26;
    internal const int IndexEntries = 65536;
    internal const int IndexLength = IndexEntries * sizeof(uint);

    internal const int VersionOffset = 8;
    internal const int HeaderLengthOffset = 12;
    internal const int DateOffset = 16;
    internal const int TransformationCountOffset = 20;
    internal const int ActiveCountOffset = 24;
    internal const int ExemptCountOffset = 32;
    internal const int MaskCountOffset = 40;
    internal const int MaskLengthOffset = 44;
    internal const int ActiveListOffsetOffset = 48;
    internal const int ExemptListOffsetOffset = 56;
    internal const int ActiveIndexOffsetOffset = 64;
    internal const int ExemptIndexOffsetOffset = 72;
    internal const int MasksOffsetOffset = 80;
    internal const int FileLengthOffset = 88;
    internal const int ChecksumOffset = 96;
    internal const int ChecksumLength = 32;
    internal const int ReservedOffset = ChecksumOffset + ChecksumLength;

    /// <summary><c>\x89OUWLF\r\n</c>: a non-ASCII first byte and a line ending catch text-mode transfers, as PNG's signature does.</summary>
    internal static ReadOnlySpan<byte> Magic => [0x89, 0x4F, 0x55, 0x57, 0x4C, 0x46, 0x0D, 0x0A];
}
