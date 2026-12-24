using System.Buffers;

using OpenUrzednik.Benchmarks.Components;

#if NET
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

#if !NET10_0_OR_GREATER
// The package's Convert.FromHexString polyfill (an extension member), compiled into its net8.0 and netstandard2.0 builds only.
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.JsonDecode;

/// <summary>A hex decoder of one hash's 128 digits.</summary>
public enum HexDecoderKind
{
    /// <summary>What the package's decoder calls: the BCL's UTF-8 <c>Convert.FromHexString</c> on .NET 10, the package's polyfill before.</summary>
    Library,

    /// <summary>The polyfill's loop on every runtime (<see cref="Hex.Scalar"/>).</summary>
    Scalar,

    /// <summary>A 256-entry table of nibble values, two lookups and one check per byte.</summary>
    Table,

    /// <summary>SSSE3: 16 digits checked and converted at once, pairs joined by <c>pmaddubsw</c> and packed (.NET on x64; else the table).</summary>
    Simd,
}

/// <summary>
/// Hex decoders of a hash's 128 UTF-8 digits into 64 bytes (#464, step 5). Each accepts upper- and lowercase digits, as the BCL does,
/// and returns false on anything else.
/// </summary>
internal static class HexDecoders
{
    // The value of each byte as a hex digit, or 0xFF.
    private static readonly byte[] Values = CreateValues();

    internal static bool Decode(HexDecoderKind kind, ReadOnlySpan<byte> utf8, Span<byte> destination) => kind switch
    {
        HexDecoderKind.Library => Convert.FromHexString(utf8, destination, out _, out _) == OperationStatus.Done,
        HexDecoderKind.Scalar => Hex.Scalar(utf8, destination),
        HexDecoderKind.Table => Table(utf8, destination),
        _ => Simd(utf8, destination),
    };

    internal static bool Table(ReadOnlySpan<byte> utf8, Span<byte> destination)
    {
        if (utf8.Length != 2 * destination.Length)
            return false;
        var values = Values;
        var invalid = 0;
        for (var i = 0; i < destination.Length; i++)
        {
            int high = values[utf8[2 * i]];
            int low = values[utf8[(2 * i) + 1]];
            invalid |= high | low;
            destination[i] = (byte)((high << 4) | low);
        }

        // Valid digits are below 16; 0xFF marks anything else.
        return (invalid & 0xF0) == 0;
    }

    internal static bool Simd(ReadOnlySpan<byte> utf8, Span<byte> destination)
    {
#if NET
        if (Ssse3.IsSupported && utf8.Length == 2 * destination.Length && utf8.Length % 32 == 0)
        {
            ref var source = ref MemoryMarshal.GetReference(utf8);
            ref var target = ref MemoryMarshal.GetReference(destination);
            var zero = Vector128.Create((byte)'0');
            var a = Vector128.Create((byte)'a');
            var nine = Vector128.Create((byte)9);
            var five = Vector128.Create((byte)5);
            var ten = Vector128.Create((byte)10);
            var lowerBit = Vector128.Create((byte)0x20);
            // pmaddubsw weights: the first digit of each pair times 16, the second times 1.
            var weights = Vector128.Create((ushort)0x0110).AsSByte();
            var valid = Vector128<byte>.AllBitsSet;
            for (var offset = 0; offset < utf8.Length; offset += 32)
            {
                var first = Nibbles(Vector128.LoadUnsafe(ref source, (nuint)offset), zero, a, nine, five, ten, lowerBit, ref valid);
                var second = Nibbles(Vector128.LoadUnsafe(ref source, (nuint)(offset + 16)), zero, a, nine, five, ten, lowerBit, ref valid);
                var pairs0 = Ssse3.MultiplyAddAdjacent(first, weights);
                var pairs1 = Ssse3.MultiplyAddAdjacent(second, weights);
                Sse2.PackUnsignedSaturate(pairs0, pairs1).StoreUnsafe(ref target, (nuint)(offset / 2));
            }

            return valid == Vector128<byte>.AllBitsSet;
        }
#endif
        return Table(utf8, destination);
    }

#if NET
    // Each digit's value (0 to 15); `valid` loses the lanes that aren't hex digits.
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "The constant vectors are loop invariants hoisted by the caller and passed in registers: bundling them would change the SIMD code the benchmark measures.")]
    private static Vector128<byte> Nibbles(Vector128<byte> digits, Vector128<byte> zero, Vector128<byte> a, Vector128<byte> nine,
        Vector128<byte> five, Vector128<byte> ten, Vector128<byte> lowerBit, ref Vector128<byte> valid)
    {
        var digit = digits - zero;
        var letter = (digits | lowerBit) - a;
        var isDigit = Vector128.Equals(Vector128.Min(digit, nine), digit);
        var isLetter = Vector128.Equals(Vector128.Min(letter, five), letter);
        valid &= isDigit | isLetter;
        return Vector128.ConditionalSelect(isDigit, digit, letter + ten);
    }
#endif

    private static byte[] CreateValues()
    {
        var values = new byte[256];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = i switch
            {
                >= '0' and <= '9' => (byte)(i - '0'),
                >= 'a' and <= 'f' => (byte)(i - 'a' + 10),
                >= 'A' and <= 'F' => (byte)(i - 'A' + 10),
                _ => 0xFF,
            };
        }

        return values;
    }
}
