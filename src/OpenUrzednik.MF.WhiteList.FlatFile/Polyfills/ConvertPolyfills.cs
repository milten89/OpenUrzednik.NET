#if !NET10_0_OR_GREATER
using System.Buffers;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>Convert.FromHexString(ReadOnlySpan&lt;byte&gt;, Span&lt;byte&gt;, out int, out int)</c> came in .NET 10: this member gives
/// netstandard2.0 and net8.0 the same signature, so the decoder's call site needs no <c>#if</c>. Like .NET's, it accepts upper- and
/// lowercase hex digits. <c>Convert.ToHexStringLower(ReadOnlySpan&lt;byte&gt;)</c> came in .NET 9: the checksum errors' hex (error paths
/// only) has the same call site on every target.
/// </summary>
internal static class ConvertPolyfills
{
    extension(Convert)
    {
        internal static OperationStatus FromHexString(ReadOnlySpan<byte> utf8Source, Span<byte> destination, out int bytesConsumed, out int bytesWritten)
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

#if !NET9_0_OR_GREATER
        internal static string ToHexStringLower(ReadOnlySpan<byte> bytes)
        {
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                chars[2 * i] = ToLowerHexDigit(bytes[i] / 16);
                chars[(2 * i) + 1] = ToLowerHexDigit(bytes[i] % 16);
            }

            return new string(chars);
        }
#endif
    }

#if !NET9_0_OR_GREATER
    private static char ToLowerHexDigit(int value) => (char)(value < 10 ? '0' + value : 'a' + value - 10);
#endif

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
#endif
