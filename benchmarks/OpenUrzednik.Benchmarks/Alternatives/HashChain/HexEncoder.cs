using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>
/// Lowercase hex encoders of a digest straight to UTF-8 bytes, the input of the next round of the hash chain (#464): a nibble loop, a
/// 256-entry table of digit pairs, and a SIMD encoder (SSSE3 or AdvSimd table lookups, 16 bytes at a time).
/// </summary>
internal static class HexEncoder
{
    // Each byte's two digits as one little-endian ushort: the high nibble's digit in the low byte, so it lands first in memory.
    private static readonly ushort[] Pairs = CreatePairs();

    private static ReadOnlySpan<byte> Digits => "0123456789abcdef"u8;

    /// <summary>One digit per nibble from <c>"0123456789abcdef"</c>.</summary>
    internal static void Nibbles(ReadOnlySpan<byte> bytes, Span<byte> utf8)
    {
        var digits = Digits;
        for (var i = 0; i < bytes.Length; i++)
        {
            utf8[2 * i] = digits[bytes[i] >> 4];
            utf8[(2 * i) + 1] = digits[bytes[i] & 15];
        }
    }

    /// <summary>Both digits of a byte at once, from a table of 256 pairs (little-endian; every target here is).</summary>
    internal static void Table(ReadOnlySpan<byte> bytes, Span<byte> utf8)
    {
        var pairs = Pairs;
        var destination = MemoryMarshal.Cast<byte, ushort>(utf8);
        for (var i = 0; i < bytes.Length; i++)
            destination[i] = pairs[bytes[i]];
    }

    /// <summary>
    /// 16 bytes at a time with table lookups in a vector register (SSSE3's <c>pshufb</c>, AdvSimd's <c>tbl</c>), the rest with the table.
    /// On .NET Framework there are no hardware intrinsics: the table.
    /// </summary>
    internal static void Simd(ReadOnlySpan<byte> bytes, Span<byte> utf8)
    {
#if NET
        if (Ssse3.IsSupported || AdvSimd.Arm64.IsSupported)
        {
            var done = 0;
            var table = Vector128.Create(Digits);
            var low = Vector128.Create((byte)0x0F);
            ref var source = ref MemoryMarshal.GetReference(bytes);
            ref var target = ref MemoryMarshal.GetReference(utf8);
            for (; done + 16 <= bytes.Length; done += 16)
            {
                var input = Vector128.LoadUnsafe(ref source, (nuint)done);
                var high = Vector128.ShiftRightLogical(input.AsUInt16(), 4).AsByte() & low;
                var lowNibbles = input & low;
                Vector128<byte> highDigits;
                Vector128<byte> lowDigits;
                Vector128<byte> first;
                Vector128<byte> second;
                if (Ssse3.IsSupported)
                {
                    highDigits = Ssse3.Shuffle(table, high);
                    lowDigits = Ssse3.Shuffle(table, lowNibbles);
                    first = Sse2.UnpackLow(highDigits, lowDigits);
                    second = Sse2.UnpackHigh(highDigits, lowDigits);
                }
                else
                {
                    highDigits = AdvSimd.Arm64.VectorTableLookup(table, high);
                    lowDigits = AdvSimd.Arm64.VectorTableLookup(table, lowNibbles);
                    first = AdvSimd.Arm64.ZipLow(highDigits, lowDigits);
                    second = AdvSimd.Arm64.ZipHigh(highDigits, lowDigits);
                }

                first.StoreUnsafe(ref target, (nuint)(2 * done));
                second.StoreUnsafe(ref target, (nuint)((2 * done) + 16));
            }

            Table(bytes.Slice(done), utf8.Slice(2 * done));
            return;
        }
#endif
        Table(bytes, utf8);
    }

    /// <summary>Lowercase hex of <paramref name="bytes"/> as a string (the verifier's reference).</summary>
    internal static string ToLowerString(ReadOnlySpan<byte> bytes)
    {
        var utf8 = new byte[bytes.Length * 2];
        Nibbles(bytes, utf8);
        return System.Text.Encoding.ASCII.GetString(utf8);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ushort[] CreatePairs()
    {
        var pairs = new ushort[256];
        var digits = Digits;
        for (var i = 0; i < pairs.Length; i++)
            pairs[i] = (ushort)(digits[i >> 4] | (digits[i & 15] << 8));
        return pairs;
    }
}
