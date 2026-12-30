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
        // Each hash is compared with the one before it in the same span, so only the span's last hash is copied aside (#485).
        for (var offset = 0; offset < hashes.Length; offset += WhiteListFlatFileHash.Size)
        {
            var hash = hashes.Slice(offset, WhiteListFlatFileHash.Size);
            if (IsSorted && Count != 0 && CompareTo(hash, offset == 0 ? _last : hashes.Slice(offset - WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size)) <= 0)
            {
                IsSorted = false;
                FirstUnsortedIndex = Count;
            }

            PrefixCounts[(hash[0] << 8) | hash[1]]++;
            Count++;
        }

        if (hashes.Length != 0)
            hashes.Slice(hashes.Length - WhiteListFlatFileHash.Size).CopyTo(_last);
    }

    // Eight big-endian ulongs, the most significant first, which is the order of the 64 bytes. Over the 3.3 million active hashes of the
    // day of 14.12.2026 the sort check takes 5.3 ms, against 9.0 ms for the scanner before #485, which compared with SequenceCompareTo
    // and copied each hash aside (.NET 10, #485's prototype).
    private static int CompareTo(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        for (var offset = 0; offset < WhiteListFlatFileHash.Size; offset += sizeof(ulong))
        {
            // CompareTo rather than `a < b ? -1 : 1` under `a != b`: that form has an equivalent mutant (ADR-0028).
            var order = BinaryPrimitives.ReadUInt64BigEndian(left.Slice(offset)).CompareTo(BinaryPrimitives.ReadUInt64BigEndian(right.Slice(offset)));
            if (order != 0)
                return order;
        }

        return 0;
    }

    /// <summary>
    /// Writes the list's prefix index: for each prefix, the position of the first hash with that prefix or a greater one, as a
    /// little-endian <see cref="uint"/> (a list holds at most 2^26 hashes), as <see cref="PrefixIndex"/> builds it.
    /// </summary>
    internal void WriteIndex(Span<byte> destination) => PrefixIndex.Write(default(FileEntries), PrefixCounts, destination);

    // The binary day file's entries: a little-endian uint per prefix.
    private readonly struct FileEntries : IPrefixIndexEntries<byte>
    {
        public void Write(Span<byte> index, int prefix, int start)
            => BinaryPrimitives.WriteUInt32LittleEndian(index.Slice(prefix * sizeof(uint)), (uint)start);
    }
}
