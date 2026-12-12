using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Follows one list of hashes as it streams by: counts them, counts each 16-bit prefix for the list's index, and finds the first hash
/// that isn't greater than the one before it (one comparison per hash, ADR-0027). It keeps scanning after that hash, so the caller
/// can finish a checksum over the whole file first.
/// </summary>
internal sealed class SortedHashScanner
{
    private readonly byte[] _last = new byte[WhiteListFlatFileHash.Size];

    internal long Count { get; private set; }

    internal bool IsSorted { get; private set; } = true;

    /// <summary>The position of the first hash out of order; meaningful only when <see cref="IsSorted"/> is false.</summary>
    internal long FirstUnsortedIndex { get; private set; }

    /// <summary>How many hashes start with each 16-bit prefix (the first two bytes, big-endian).</summary>
    internal int[] PrefixCounts { get; } = new int[BinaryDayFormat.IndexEntries];

    /// <summary>Adds whole hashes, 64 bytes each.</summary>
    internal void Add(ReadOnlySpan<byte> hashes)
    {
        for (var offset = 0; offset < hashes.Length; offset += WhiteListFlatFileHash.Size)
        {
            var hash = hashes.Slice(offset, WhiteListFlatFileHash.Size);
            if (IsSorted && Count != 0 && hash.SequenceCompareTo(_last) <= 0)
            {
                IsSorted = false;
                FirstUnsortedIndex = Count;
            }

            hash.CopyTo(_last);
            PrefixCounts[(hash[0] << 8) | hash[1]]++;
            Count++;
        }
    }

    /// <summary>
    /// Writes the list's prefix index: for each prefix, the position of the first hash with that prefix or a greater one, as a
    /// little-endian <see cref="uint"/> (a list holds at most 2^26 hashes).
    /// </summary>
    internal void WriteIndex(Span<byte> destination)
    {
        uint start = 0;
        for (var prefix = 0; prefix < BinaryDayFormat.IndexEntries; prefix++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(prefix * sizeof(uint)), start);
            start += (uint)PrefixCounts[prefix];
        }
    }
}
