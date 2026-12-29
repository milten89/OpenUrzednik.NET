using System.Buffers.Binary;
using System.Runtime.CompilerServices;

using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

#if NET
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.Compare;

/// <summary>
/// Order and equality of two 64-byte hashes held as raw bytes (#464, step 4): the bytes in order, as the ministry sorts them. The struct
/// itself (<see cref="WhiteListFlatFileHash"/>, eight big-endian <see cref="ulong"/> fields) is the baseline; these work on the bytes a
/// mapped file or a read buffer holds.
/// </summary>
internal static class HashComparers
{
    /// <summary><c>SequenceCompareTo</c>, as the package's sort check and the prototype stores do.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SequenceCompare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => left.SequenceCompareTo(right);

    /// <summary>Eight big-endian <see cref="ulong"/> reads of each side, compared in order until one differs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int UlongCompare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        for (var offset = 0; offset < WhiteListFlatFileHash.Size; offset += 8)
        {
            var a = BinaryPrimitives.ReadUInt64BigEndian(left.Slice(offset));
            var b = BinaryPrimitives.ReadUInt64BigEndian(right.Slice(offset));
            if (a != b)
                return a < b ? -1 : 1;
        }

        return 0;
    }

    /// <summary>
    /// Two 256-bit equality masks find the first byte that differs, and that byte decides (.NET; on .NET Framework, as
    /// <see cref="UlongCompare"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int VectorCompare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
#if NET
        if (Vector256.IsHardwareAccelerated)
        {
            ref var a = ref MemoryMarshal.GetReference(left);
            ref var b = ref MemoryMarshal.GetReference(right);
            var equal = Vector256.Equals(Vector256.LoadUnsafe(ref a), Vector256.LoadUnsafe(ref b)).ExtractMostSignificantBits();
            if (equal != uint.MaxValue)
            {
                var index = BitOperations.TrailingZeroCount(~equal);
                return left[index].CompareTo(right[index]);
            }

            equal = Vector256.Equals(Vector256.LoadUnsafe(ref a, 32), Vector256.LoadUnsafe(ref b, 32)).ExtractMostSignificantBits();
            if (equal != uint.MaxValue)
            {
                var index = 32 + BitOperations.TrailingZeroCount(~equal);
                return left[index].CompareTo(right[index]);
            }

            return 0;
        }
#endif
        return UlongCompare(left, right);
    }

    /// <summary><c>SequenceEqual</c> over the 64 bytes.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SequenceEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => left.SequenceEqual(right);

    /// <summary>Two 256-bit compares (.NET; on .NET Framework, <c>SequenceEqual</c>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool VectorEquals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
#if NET
        if (Vector256.IsHardwareAccelerated)
        {
            ref var a = ref MemoryMarshal.GetReference(left);
            ref var b = ref MemoryMarshal.GetReference(right);
            return Vector256.LoadUnsafe(ref a) == Vector256.LoadUnsafe(ref b) && Vector256.LoadUnsafe(ref a, 32) == Vector256.LoadUnsafe(ref b, 32);
        }
#endif
        return left.SequenceEqual(right);
    }
}

/// <summary>What a sort check of one list found: as <see cref="SortedHashScanner"/> reports it.</summary>
internal sealed class SortCheckResult
{
    internal bool IsSorted { get; set; } = true;

    internal long FirstUnsortedIndex { get; set; }

    internal long Count { get; set; }

    internal int[] PrefixCounts { get; } = new int[BinaryDayFormat.IndexEntries];

    internal bool SameAs(SortedHashScanner scanner)
        => IsSorted == scanner.IsSorted && SameFirstUnsorted(scanner) && Count == scanner.Count
            && PrefixCounts.AsSpan().SequenceEqual(scanner.PrefixCounts);

    private bool SameFirstUnsorted(SortedHashScanner scanner) => IsSorted || FirstUnsortedIndex == scanner.FirstUnsortedIndex;
}

/// <summary>
/// The sort check of a list as it streams by (#464, step 4): count the hashes and each 16-bit prefix, and find the first hash not
/// greater than the one before it. The package's <see cref="SortedHashScanner"/> compares each hash with its neighbour in the same
/// span, as eight <see cref="ulong"/>s, and copies only a span's last hash aside (#485; before it, it copied each hash and compared
/// with <c>SequenceCompareTo</c>); these compare by each of <see cref="HashComparers"/> over the whole list.
/// </summary>
internal static class SortChecks
{
    /// <summary>The package's scanner over the whole list.</summary>
    internal static SortedHashScanner Scanner(ReadOnlySpan<byte> hashes)
    {
        var scanner = new SortedHashScanner();
        scanner.Add(hashes);
        return scanner;
    }

    internal static SortCheckResult Sequence(ReadOnlySpan<byte> hashes) => Check<SequenceOrder>(hashes);

    internal static SortCheckResult Ulong(ReadOnlySpan<byte> hashes) => Check<UlongOrder>(hashes);

    internal static SortCheckResult Vector(ReadOnlySpan<byte> hashes) => Check<VectorOrder>(hashes);

    private static SortCheckResult Check<TOrder>(ReadOnlySpan<byte> hashes)
        where TOrder : struct, IOrder
    {
        var result = new SortCheckResult();
        var counts = result.PrefixCounts;
        var order = default(TOrder);
        var count = hashes.Length / WhiteListFlatFileHash.Size;
        for (var i = 0; i < count; i++)
        {
            var hash = hashes.Slice(i * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size);
            if (i != 0 && result.IsSorted && order.Compare(hash, hashes.Slice((i - 1) * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size)) <= 0)
            {
                result.IsSorted = false;
                result.FirstUnsortedIndex = i;
            }

            counts[(hash[0] << 8) | hash[1]]++;
        }

        result.Count = count;
        return result;
    }

    private interface IOrder
    {
        int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right);
    }

    private readonly struct SequenceOrder : IOrder
    {
        public int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => HashComparers.SequenceCompare(left, right);
    }

    private readonly struct UlongOrder : IOrder
    {
        public int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => HashComparers.UlongCompare(left, right);
    }

    private readonly struct VectorOrder : IOrder
    {
        public int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right) => HashComparers.VectorCompare(left, right);
    }
}
