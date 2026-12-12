namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// The binary day file, version 1 (ADR-0027): a little-endian header of <see cref="HeaderLength"/> bytes, then the active list, the
/// exempt list (64 bytes per hash, sorted), one prefix index per list (<see cref="IndexEntries"/> little-endian <see cref="uint"/>
/// bucket starts) and the masks (<see cref="MaskLength"/> ASCII bytes each).
/// </summary>
/// <remarks>
/// Header fields, by offset: 0 magic (8 bytes), 8 version (u32), 12 header length (u32), 16 date (i32, yyyymmdd), 20 rounds (i32),
/// 24 active count (i64), 32 exempt count (i64), 40 mask count (i32), 44 mask length (i32), 48–80 the offsets of the active list,
/// the exempt list, the active index, the exempt index and the masks (i64 each), 88 file length (i64), 96 the SHA-256 of bytes
/// [<see cref="HeaderLength"/>, end) followed by header bytes [0, 96), then zeros up to <see cref="HeaderLength"/>.
/// </remarks>
internal static class BinaryDayFormat
{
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
