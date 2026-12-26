#if NET
using System.Buffers;
#endif

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Decodes the hex digits of a hash (128 UTF-8 digits into 64 bytes: the day file's JSON, the archive's <c>.sha512sum</c> entry). Upper-
/// and lowercase digits are valid, as in <c>Convert.FromHexString</c>.
/// </summary>
internal static class HexDigits
{
    // The value of each byte as a hex digit, or 0xFF.
    private static readonly byte[] Values = CreateValues();

    /// <summary>
    /// Decodes <paramref name="utf8"/>, two digits per byte, into <paramref name="destination"/>. False when it holds anything but hex
    /// digits; the destination's content is then unspecified. The caller makes <paramref name="utf8"/> exactly twice as long as
    /// <paramref name="destination"/>: the .NET and netstandard2.0 decoders answer a text of another length differently.
    /// </summary>
    /// <remarks>
    /// .NET has the BCL's vectorized <c>Convert.FromHexString</c> over UTF-8 (.NET 10); netstandard2.0 has <see cref="TryDecodeTable"/>.
    /// </remarks>
    internal static bool TryDecode(ReadOnlySpan<byte> utf8, Span<byte> destination)
    {
#if NET
        return Convert.FromHexString(utf8, destination, out _, out _) == OperationStatus.Done;
#else
        return TryDecodeTable(utf8, destination);
#endif
    }

    /// <summary>
    /// The table decoder of <see cref="TryDecode"/> on netstandard2.0: two lookups per byte and one check at the end. It is compiled on
    /// every target, so the .NET tests reach it. The caller makes <paramref name="utf8"/> exactly twice as long as <paramref name="destination"/>.
    /// </summary>
    internal static bool TryDecodeTable(ReadOnlySpan<byte> utf8, Span<byte> destination)
    {
        var values = Values;
        var invalid = 0;
        for (var i = 0; i < destination.Length; i++)
        {
            int high = values[utf8[2 * i]];
            int low = values[utf8[(2 * i) + 1]];
            invalid |= high | low;
            destination[i] = (byte)((high << 4) | low);
        }

        // A hex digit's value is below 16; 0xFF marks anything else.
        return (invalid & 0xF0) == 0;
    }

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
