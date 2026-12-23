namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// The masks of virtual accounts: 26 ASCII characters each, digits (the bank's number in clear), <c>X</c> (left as is) and <c>Y</c>
/// (copied from the account).
/// </summary>
internal static class DayMasks
{
    internal static bool IsValid(ReadOnlySpan<byte> mask)
    {
        if (mask.Length != BinaryDayFormat.MaskLength)
            return false;

        foreach (var c in mask)
        {
            if (c != (byte)'X' && c != (byte)'Y' && (c < (byte)'0' || c > (byte)'9'))
                return false;
        }

        return true;
    }

    /// <summary>The same check of a mask a hot store gave back as text (<see cref="WhiteListFlatFileDayInfo.Masks"/>).</summary>
    internal static bool IsValid(ReadOnlySpan<char> mask)
    {
        if (mask.Length != BinaryDayFormat.MaskLength)
            return false;

        foreach (var c in mask)
        {
            if (c != 'X' && c != 'Y' && (c < '0' || c > '9'))
                return false;
        }

        return true;
    }
}
