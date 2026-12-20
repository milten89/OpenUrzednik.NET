using System.Buffers;

#if !NET10_0_OR_GREATER
// The package's Convert.FromHexString polyfill (an extension member), compiled into its net8.0 and netstandard2.0 builds only.
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// The two hex decoders of a hash's 128 digits (#362): the one the package's decoder calls on this runtime (<c>Convert.FromHexString</c>
/// over UTF-8: the BCL's on .NET 10 and later, the package's polyfill on net8.0 and .NET Framework), and the polyfill's loop
/// compiled here, the same code on every runtime.
/// </summary>
internal static class Hex
{
    /// <summary>What the package's decoder calls (<c>JsonDayDecoder</c>).</summary>
    internal static bool Library(ReadOnlySpan<byte> utf8, Span<byte> destination)
        => Convert.FromHexString(utf8, destination, out _, out _) == OperationStatus.Done;

    /// <summary>The polyfill's decode loop, on every runtime (see <see cref="FromHexStringPolyfill"/>).</summary>
    internal static bool Scalar(ReadOnlySpan<byte> utf8, Span<byte> destination)
        => FromHexStringPolyfill(utf8, destination, out _, out _) == OperationStatus.Done;

    // Copied verbatim from src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/ConvertPolyfills.cs (the loop and FromHexDigit below):
    // keep it in sync with that file, or the Scalar benchmark measures something the package no longer runs.
    private static OperationStatus FromHexStringPolyfill(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesConsumed, out int bytesWritten)
    {
        bytesConsumed = 0;
        bytesWritten = 0;
        while (utf8Source.Length - bytesConsumed >= 2)
        {
            if (bytesWritten == destination.Length)
                return OperationStatus.DestinationTooSmall;

            var high = FromHexDigit(utf8Source[bytesConsumed]);
            var low = FromHexDigit(utf8Source[bytesConsumed + 1]);
            if ((high | low) < 0)
                return OperationStatus.InvalidData;

            destination[bytesWritten++] = (byte)((high << 4) | low);
            bytesConsumed += 2;
        }

        if (bytesConsumed == utf8Source.Length)
            return OperationStatus.Done;
        return FromHexDigit(utf8Source[bytesConsumed]) < 0 ? OperationStatus.InvalidData : OperationStatus.NeedMoreData;
    }

    /// <summary>Lowercase hex digits of <paramref name="bytes"/>, as UTF-8.</summary>
    internal static byte[] ToUtf8(ReadOnlySpan<byte> bytes)
    {
        const string digits = "0123456789abcdef";
        var text = new byte[bytes.Length * 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            text[2 * i] = (byte)digits[bytes[i] >> 4];
            text[(2 * i) + 1] = (byte)digits[bytes[i] & 15];
        }

        return text;
    }

    private static int FromHexDigit(byte c)
    {
        if (c >= (byte)'0' && c <= (byte)'9')
            return c - '0';
        if (c >= (byte)'a' && c <= (byte)'f')
            return c - 'a' + 10;
        if (c >= (byte)'A' && c <= (byte)'F')
            return c - 'A' + 10;
        return -1;
    }
}
