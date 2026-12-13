namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// A day as the number <c>yyyymmdd</c>, the form of the ministry's <c>dataGenerowaniaDanych</c> and of the binary day file's header.
/// </summary>
internal static class DayDate
{
    internal static int ToNumber(DateOnly date) => (date.Year * 10_000) + (date.Month * 100) + date.Day;

    internal static bool TryFromNumber(int number, out DateOnly date)
    {
        var year = number / 10_000;
        var month = number / 100 % 100;
        var day = number % 100;
        if (year < 1 || year > 9999 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            date = default;
            return false;
        }

        date = new DateOnly(year, month, day);
        return true;
    }

    /// <summary>
    /// Parses 1 to 9 ASCII digits, nothing else (no sign, no spaces), as a non-negative number.
    /// </summary>
    internal static bool TryParseDigits(ReadOnlySpan<byte> text, out int value)
    {
        value = 0;
        if (text.Length < 1 || text.Length > 9)
            return false;

        foreach (var c in text)
        {
            var digit = c - (byte)'0';
            if (digit < 0 || digit > 9)
                return false;
            value = (value * 10) + digit;
        }

        return true;
    }
}
