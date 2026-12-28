using System.Buffers.Binary;
using System.IO.Hashing;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// The checksums of a binary day file (<see cref="BinaryDayFormat"/>, #506): one XXH3-64 per <see cref="BinaryDayFormat.BlockSize"/>-byte
/// block from the active list to the block table, and the header's XXH128 of its own fields and the table. Both come from
/// <c>System.IO.Hashing</c> (ADR-0027).
/// </summary>
internal static class BlockTable
{
    // The padding's reference: the zeros between the masks and the table are fewer than a block.
    private static readonly byte[] Zeros = new byte[BinaryDayFormat.BlockSize];

    /// <summary>The XXH3-64 (seed 0) of one block, as the table holds it.</summary>
    internal static ulong Hash(ReadOnlySpan<byte> block) => XxHash3.HashToUInt64(block);

    /// <summary>The offset in the file of block <paramref name="block"/>.</summary>
    internal static long Offset(long block) => BinaryDayFormat.ActiveListOffset + (block * BinaryDayFormat.BlockSize);

    /// <summary>The block that holds the byte at <paramref name="offset"/> (at least <see cref="BinaryDayFormat.ActiveListOffset"/>).</summary>
    internal static long Of(long offset) => (offset - BinaryDayFormat.ActiveListOffset) / BinaryDayFormat.BlockSize;

    /// <summary>The table's entry of block <paramref name="block"/>, little-endian.</summary>
    internal static ulong Entry(ReadOnlySpan<byte> table, long block)
        => BinaryPrimitives.ReadUInt64LittleEndian(table.Slice((int)(block * BinaryDayFormat.BlockChecksumLength), BinaryDayFormat.BlockChecksumLength));

    /// <summary>
    /// Whether <paramref name="padding"/>, the bytes between the masks and the table (fewer than <see cref="BinaryDayFormat.BlockSize"/>),
    /// are all zeros, as the writer leaves them.
    /// </summary>
    internal static bool IsPadding(ReadOnlySpan<byte> padding) => padding.SequenceEqual(Zeros.AsSpan(0, padding.Length));

    /// <summary>
    /// Writes the header's checksum into <paramref name="destination"/> (<see cref="BinaryDayFormat.ChecksumLength"/> bytes): the XXH128
    /// (seed 0, big-endian) of the header's bytes [0, <see cref="BinaryDayFormat.ChecksumOffset"/>), then the whole table.
    /// </summary>
    internal static void Checksum(ReadOnlySpan<byte> header, ReadOnlySpan<byte> table, Span<byte> destination)
    {
        var hash = new XxHash128();
        hash.Append(header.Slice(0, BinaryDayFormat.ChecksumOffset));
        hash.Append(table);
        hash.GetHashAndReset(destination);
    }
}
