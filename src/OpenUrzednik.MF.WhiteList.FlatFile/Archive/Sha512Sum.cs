using System.Buffers;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Reads the checksum of the archive's <c>.sha512sum</c> entry, a line in the format of GNU <c>sha512sum</c>: 128 hex digits, then
/// the end of the entry or whitespace (before the file's name, which isn't checked: the archive's entry names are).
/// </summary>
internal static class Sha512Sum
{
    internal const int HashLength = 64;

    private const int HexLength = HashLength * 2;

    /// <summary>
    /// Parses the entry's content into <paramref name="hash"/>; false when it doesn't start with a checksum.
    /// </summary>
    internal static bool TryParse(ReadOnlySpan<byte> content, Span<byte> hash)
    {
        if (content.Length < HexLength || (content.Length > HexLength && !IsSeparator(content[HexLength])))
            return false;

        return Convert.FromHexString(content.Slice(0, HexLength), hash, out _, out _) == OperationStatus.Done;
    }

    private static bool IsSeparator(byte c) => c is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';
}
