using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The first message of a hash chain (ADR-0027): <c>yyyyMMdd</c> of the file's day, the NIP's 10 digits and, for a pair, the account's
/// 26 digits, as ASCII (the UTF-8 of digits). The digits are the shared validators' normalized ones, so the caller checked them.
/// </summary>
internal static class ChainInput
{
    internal const int NipLength = 10;
    internal const int AccountLength = 26;

    /// <summary>The length of a NIP-only message: date and NIP.</summary>
    internal const int NipMessageLength = DayDate.Length + NipLength;

    /// <summary>The length of a pair's message: date, NIP and account.</summary>
    internal const int PairMessageLength = NipMessageLength + AccountLength;

    /// <summary>Writes <c>yyyyMMdd</c> and the NIP's digits into the first <see cref="NipMessageLength"/> bytes.</summary>
    internal static void WriteNip(Span<byte> message, DateOnly date, string nip)
    {
        WriteNumber(message.Slice(0, 4), date.Year);
        WriteNumber(message.Slice(4, 2), date.Month);
        WriteNumber(message.Slice(6, 2), date.Day);
        WriteDigits(message.Slice(DayDate.Length, NipLength), nip.AsSpan());
    }

    /// <summary>Writes the account's 26 digits after the date and the NIP.</summary>
    internal static void WriteAccount(Span<byte> message, ReadOnlySpan<char> account)
        => WriteDigits(message.Slice(NipMessageLength, AccountLength), account);

    // Characters below 128 (digits, and a mask's X): their UTF-8 is the character's code.
    private static void WriteDigits(Span<byte> destination, ReadOnlySpan<char> digits)
    {
        for (var i = 0; i < destination.Length; i++)
            destination[i] = (byte)digits[i];
    }

    // Zero-padded decimal digits from the right.
    private static void WriteNumber(Span<byte> destination, int value)
    {
        for (var i = destination.Length - 1; i >= 0; i--)
        {
            destination[i] = (byte)('0' + (value % 10));
            value /= 10;
        }
    }
}
