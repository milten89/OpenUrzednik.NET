// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/Convert.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/System/HexConverter.cs
// A benchmark component, not a polyfill: FromHexStringPolyfill and its helpers below are .NET's scalar decoder as the package's
// Convert.FromHexString polyfill had it until #482 (ported from these dotnet/runtime files; the package decodes with
// Common/HexDigits.cs now), kept as the baseline.
using System.Buffers;
using System.Text;

#if !NET10_0_OR_GREATER
// The package's Convert.ToHexStringLower polyfill (an extension member), compiled into its netstandard2.0 build only.
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// The two hex decoders of a hash's 128 digits (#362): the one the package's decoder calls on this runtime (<see cref="HexDigits.TryDecode"/>:
/// the BCL's <c>Convert.FromHexString</c> over UTF-8 on .NET 10 and later, the table decoder on .NET Framework), and .NET's scalar loop
/// as the package's polyfill had it before #482, compiled here, the same code on every runtime.
/// </summary>
internal static class Hex
{
    /// <summary>What the package's decoder calls (<c>JsonDayDecoder</c>).</summary>
    internal static bool Library(ReadOnlySpan<byte> utf8, Span<byte> destination)
        => HexDigits.TryDecode(utf8, destination);

    /// <summary>.NET's scalar decode loop as the package's polyfill had it, on every runtime (see <see cref="FromHexStringPolyfill"/>).</summary>
    internal static bool Scalar(ReadOnlySpan<byte> utf8, Span<byte> destination)
        => FromHexStringPolyfill(utf8, destination, out _, out _) == OperationStatus.Done;

    // The package's polyfill until #482 (FromHexString, TryDecodeFromUtf8, FromChar and CharToHexLookup below; ported from dotnet/runtime,
    // MIT, at the commit in the header): the baseline the Library decoder is measured against, so leave it as it is.
    private static OperationStatus FromHexStringPolyfill(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesConsumed, out int bytesWritten)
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

    /// <summary>Lowercase hex digits of <paramref name="bytes"/>, as UTF-8.</summary>
    internal static byte[] ToUtf8(ReadOnlySpan<byte> bytes) => Encoding.ASCII.GetBytes(Convert.ToHexStringLower(bytes));

    // HexConverter.TryDecodeFromUtf8_Scalar: utf8Source holds exactly two digits per byte of destination.
    private static bool TryDecodeFromUtf8(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesProcessed)
    {
        var i = 0;
        var j = 0;
        var byteLo = 0;
        var byteHi = 0;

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
