// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Convert.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/System/HexConverter.cs
// Ported from dotnet/runtime: Convert.FromHexString(ReadOnlySpan<byte>, Span<byte>, out int,
// out int) (src/libraries/System.Private.CoreLib/src/System/Convert.cs) and the scalar decoder it falls back to
// (src/libraries/Common/src/System/HexConverter.cs: TryDecodeFromUtf8_Scalar, FromChar and CharToHexLookup; the SIMD path is left
// out, it gives the same results). Math.DivRem's tuple overload is .NET-only, so the quotient and remainder are computed in place.
// One addition, #482: a table loop over the valid digit pairs ahead of the scalar loop (the benchmarks measured the scalar loop at 7 ns
// per byte on .NET Framework), with the same results.
// tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/ConvertPolyfillsTest.FromHexString.cs runs .NET's tests of the member on
// it (net472) and on the BCL (net10.0); ConvertPolyfillsTest.FromHexString_Decoding.cs adds tests of the table loop (every byte value
// as a digit, every position, every length) against a reference decoder, on both.
#if !NET
using System.Buffers;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>Convert.FromHexString(ReadOnlySpan&lt;byte&gt;, Span&lt;byte&gt;, out int, out int)</c> came in .NET 10: this member gives
/// netstandard2.0 the same signature, so the decoder's call site needs no <c>#if</c>. Like .NET's, it accepts upper- and
/// lowercase hex digits. <c>Convert.ToHexStringLower(ReadOnlySpan&lt;byte&gt;)</c> came in .NET 9: the checksum errors' hex (error paths
/// only) has the same call site on every target.
/// </summary>
internal static class ConvertPolyfills
{
    extension(Convert)
    {
        internal static OperationStatus FromHexString(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesConsumed, out int bytesWritten)
        {
            var quotient = utf8Source.Length / 2;
            var remainder = utf8Source.Length % 2;

            if (quotient == 0)
            {
                bytesConsumed = 0;
                bytesWritten = 0;

                return (remainder == 1) ? OperationStatus.NeedMoreData : OperationStatus.Done;
            }

            OperationStatus result;

            if (destination.Length < quotient)
            {
                utf8Source = utf8Source.Slice(0, destination.Length * 2);
                quotient = destination.Length;
                result = OperationStatus.DestinationTooSmall;
            }
            else
            {
                if (remainder == 1)
                {
                    utf8Source = utf8Source.Slice(0, utf8Source.Length - 1);
                    result = OperationStatus.NeedMoreData;
                }
                else
                {
                    result = OperationStatus.Done;
                }

                destination = destination.Slice(0, quotient);
            }

            if (!TryDecodeFromUtf8(utf8Source, destination, out bytesConsumed))
            {
                bytesWritten = bytesConsumed / 2;
                return OperationStatus.InvalidData;
            }

            bytesWritten = quotient;
            bytesConsumed = utf8Source.Length;
            return result;
        }

        internal static string ToHexStringLower(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0)
                return string.Empty;

            ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes.Length, int.MaxValue / 2, nameof(bytes));

            // HexConverter.ToString, downlevel branch.
            var result = (bytes.Length > 16) ? new char[bytes.Length * 2].AsSpan() : stackalloc char[bytes.Length * 2];
            var pos = 0;
            foreach (var b in bytes)
            {
                ToCharsBuffer(b, result, pos, LowerCasing);
                pos += 2;
            }

            return result.ToString();
        }
    }

    // HexConverter.Casing.Lower: the bits that turn 'A'-'F' into 'a'-'f' (digits keep them already).
    private const uint LowerCasing = 0x2020U;

    // HexConverter.ToCharsBuffer.
    private static void ToCharsBuffer(byte value, Span<char> buffer, int startingIndex, uint casing)
    {
        var difference = ((value & 0xF0U) << 4) + (value & 0x0FU) - 0x8989U;
        var packedResult = ((((uint)(-(int)difference) & 0x7070U) >> 4) + difference + 0xB9B9U) | casing;

        buffer[startingIndex + 1] = (char)(packedResult & 0xFF);
        buffer[startingIndex] = (char)(packedResult >> 8);
    }

    // HexConverter.TryDecodeFromUtf8_Scalar: utf8Source holds exactly two digits per byte of destination.
    private static bool TryDecodeFromUtf8(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesProcessed)
    {
        var i = 0;
        var j = 0;
        var byteLo = 0;
        var byteHi = 0;

        // Not in .NET (#482): the table loop below runs on every digit pair that is valid, a pair of lookups and one test each
        // (FromChar's range check and the span property are what the scalar loop spends its time on). At the first pair that
        // isn't, it hands over to the scalar loop, which finds it again and sets byteLo, byteHi and bytesProcessed as .NET's does,
        // so the result of an invalid input is the same, and no byte after the valid prefix is written.
        var values = HexValues;
        while (j < destination.Length)
        {
            int high = values[utf8Source[i]];
            int low = values[utf8Source[i + 1]];

            // A hex digit's value is below 16, anything else is 0xFF.
            if (((high | low) & 0xF0) != 0)
                break;

            destination[j++] = (byte)((high << 4) | low);
            i += 2;
        }

        while (j < destination.Length)
        {
            byteLo = FromChar(utf8Source[i + 1]);
            byteHi = FromChar(utf8Source[i]);

            // byteHi hasn't been shifted to the high half yet, so the only way the bitwise or produces this pattern
            // is if either byteHi or byteLo was not a hex character.
            if ((byteLo | byteHi) == 0xFF)
                break;

            destination[j++] = (byte)((byteHi << 4) | byteLo);
            i += 2;
        }

        if (byteLo == 0xFF)
            i++;

        bytesProcessed = i;
        return (byteLo | byteHi) != 0xFF;
    }

    // CharToHexLookup as an array: the loop above indexes it with a byte, so no bounds check is left, and an array is cheaper to index
    // than a span on .NET Framework.
    private static readonly byte[] HexValues = CharToHexLookup.ToArray();

    private static int FromChar(int c) => (c >= CharToHexLookup.Length) ? 0xFF : CharToHexLookup[c];

    /// <summary>Map from an ASCII char to its hex value, e.g. arr['b'] == 11. 0xFF means it's not a hex digit.</summary>
    private static ReadOnlySpan<byte> CharToHexLookup =>
    [
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 15
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 31
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 47
        0x0,  0x1,  0x2,  0x3,  0x4,  0x5,  0x6,  0x7,  0x8,  0x9,  0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 63
        0xFF, 0xA,  0xB,  0xC,  0xD,  0xE,  0xF,  0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 79
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 95
        0xFF, 0xa,  0xb,  0xc,  0xd,  0xe,  0xf,  0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 111
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 127
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 143
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 159
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 175
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 191
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 207
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 223
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, // 239
        0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF  // 255
    ];
}
#endif
