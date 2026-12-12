namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Lowercase hex of a checksum, for <see cref="WhiteListFlatFileChecksumMismatchError"/> (never of a list's hash). Only error paths
/// use it, so one helper serves every target.
/// </summary>
internal static class LowerHex
{
    internal static string ToString(ReadOnlySpan<byte> bytes)
    {
        var chars = new char[bytes.Length * 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[2 * i] = Digit(bytes[i] / 16);
            chars[(2 * i) + 1] = Digit(bytes[i] % 16);
        }

        return new string(chars);
    }

    private static char Digit(int value) => (char)(value < 10 ? '0' + value : 'a' + value - 10);
}
