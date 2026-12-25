using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Checks the 32-byte start header of a 7z archive before SharpCompress reads it: the signature, major version 0, the CRC-32 of the
/// header's last 20 bytes, and a next header (the archive's file list, at the end of the file) that isn't empty, lies within the file
/// and is at most <see cref="MaxNextHeaderSize"/> bytes.
/// </summary>
/// <remarks>
/// SharpCompress allocates the next header from <c>NextHeaderSize</c> (GHSA-7jcq-g98g-83v5, no fixed version stated; ADR-0024), so
/// the package bounds it itself. The ministry's header, packed with LZMA, takes a few dozen bytes; the limit leaves room for an
/// unpacked one.
/// </remarks>
internal static class SevenZipStartHeader
{
    internal const int Length = 32;

    internal const ulong MaxNextHeaderSize = 64 * 1024;

    private const uint CrcPolynomial = 0xEDB88320;

    private static ReadOnlySpan<byte> Signature => [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C];

    /// <summary>
    /// Checks the start header of an archive of <paramref name="archiveLength"/> bytes.
    /// </summary>
    /// <param name="header">The archive's first <see cref="Length"/> bytes.</param>
    /// <param name="archiveLength">The archive's length, at least <see cref="Length"/>.</param>
    internal static bool IsValid(ReadOnlySpan<byte> header, long archiveLength)
    {
        // Bytes 12..31 (the offset and size of the next header and its CRC) are covered by the CRC at 8.
        var after = (ulong)(archiveLength - Length);
        var nextHeaderOffset = BinaryPrimitives.ReadUInt64LittleEndian(header.Slice(12));
        var nextHeaderSize = BinaryPrimitives.ReadUInt64LittleEndian(header.Slice(20));
        return header.StartsWith(Signature)
            && header[6] == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(8)) == Crc32(header.Slice(12, 20))
            && IsNextHeaderInside(nextHeaderOffset, nextHeaderSize, after);
    }

    // A next header of at most MaxNextHeaderSize bytes, not empty, that ends within the `after` bytes after the start header.
    private static bool IsNextHeaderInside(ulong offset, ulong size, ulong after)
        => size != 0
            && size <= MaxNextHeaderSize
            && size <= after
            && offset <= after - size;

    /// <summary>Where the next header starts in the archive; for a header <see cref="IsValid"/> accepted.</summary>
    internal static long NextHeaderStart(ReadOnlySpan<byte> header) => Length + (long)BinaryPrimitives.ReadUInt64LittleEndian(header.Slice(12));

    /// <summary>The next header's size, 1 to <see cref="MaxNextHeaderSize"/>; for a header <see cref="IsValid"/> accepted.</summary>
    internal static int NextHeaderSize(ReadOnlySpan<byte> header) => (int)BinaryPrimitives.ReadUInt64LittleEndian(header.Slice(20));

    // The CRC-32 of 7z (and ZIP), bit by bit: it runs once per archive over 20 bytes, so it needs no table. A division, not a shift:
    // on a uint, >>> is the same as >>, an equivalent mutant (ADR-0028).
    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc / 2) ^ (CrcPolynomial & (0u - (crc & 1)));
        }

        return ~crc;
    }
}
