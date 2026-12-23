namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The mask candidates of an account (ADR-0027, the ministry's specification): for each mask of the day whose bank digits (positions
/// 3 to 10) equal the account's, in the day's mask order, the account as the mask shows it: each <c>Y</c> takes the account's digit at
/// that position, and each <c>X</c> (the check digits included) stays <c>X</c>. A virtual account is on the list only through such a
/// candidate.
/// </summary>
internal static class MaskCandidates
{
    private const int BankStart = 2;
    private const int BankLength = 8;

    /// <summary>
    /// Builds the chain messages of the candidates: <paramref name="prefix"/> (the date and the NIP) and the candidate account, one
    /// message of <see cref="ChainInput.PairMessageLength"/> bytes after another.
    /// </summary>
    /// <param name="masks">The day's masks, each checked (26 characters: digits, <c>X</c>, <c>Y</c>).</param>
    /// <param name="account">The account's 26 normalized digits.</param>
    /// <param name="prefix">The first <see cref="ChainInput.NipMessageLength"/> bytes of every message.</param>
    /// <param name="count">The number of candidates; 0 when no mask is of the account's bank.</param>
    /// <returns>The messages, or an empty array when there are none.</returns>
    internal static byte[] Messages(IReadOnlyList<string> masks, string account, ReadOnlySpan<byte> prefix, out int count)
    {
        var bank = account.AsSpan(BankStart, BankLength);
        count = 0;
        for (var i = 0; i < masks.Count; i++)
        {
            if (masks[i].AsSpan(BankStart, BankLength).SequenceEqual(bank))
                count++;
        }

        if (count == 0)
            return [];

        var messages = new byte[count * ChainInput.PairMessageLength];
        var offset = 0;
        for (var i = 0; i < masks.Count; i++)
        {
            var mask = masks[i];
            if (!mask.AsSpan(BankStart, BankLength).SequenceEqual(bank))
                continue;

            var message = messages.AsSpan(offset, ChainInput.PairMessageLength);
            prefix.CopyTo(message);
            var candidate = message.Slice(ChainInput.NipMessageLength);
            for (var position = 0; position < ChainInput.AccountLength; position++)
                candidate[position] = (byte)(mask[position] == 'Y' ? account[position] : mask[position]);
            offset += ChainInput.PairMessageLength;
        }

        return messages;
    }
}
