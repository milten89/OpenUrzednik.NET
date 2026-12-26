namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// A day as the number <c>yyyymmdd</c>, the form of the ministry's <c>dataGenerowaniaDanych</c> and of the binary day file's header, and as its text <see cref="Format"/>, the form of the ministry's and the store's file names.
/// </summary>
internal static class DayDate
{
    /// <summary>The day as text, the form of the ministry's file names and of the store's: <c>yyyyMMdd</c>, formatted invariantly.</summary>
    internal const string Format = "yyyyMMdd";

    /// <summary>The length of <see cref="Format"/>'s text, and of the number's digits.</summary>
    internal const int Length = 8;

    internal static int ToNumber(DateOnly date) => (date.Year * 10_000) + (date.Month * 100) + date.Day;

    internal static bool TryFromNumber(int number, out DateOnly date)
    {
        var year = number / 10_000;
        var month = number / 100 % 100;
        var day = number % 100;
        // DaysInMonth runs only for a valid year and month: || stops at the first part that is true.
        if (!IsInRange(year, 1, 9999) || !IsInRange(month, 1, 12) || !IsInRange(day, 1, DateTime.DaysInMonth(year, month)))
        {
            date = default;
            return false;
        }

        date = new DateOnly(year, month, day);
        return true;
    }

    private static bool IsInRange(int value, int min, int max) => value >= min && value <= max;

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
