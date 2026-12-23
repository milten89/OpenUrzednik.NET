using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Checks a NIP, or a NIP and a bank account, against a day of the MF White List flat file kept in a hot store
/// (<see cref="IWhiteListFlatFileStore"/>, ADR-0027), without calling the API.
/// </summary>
/// <remarks>
/// <para>
/// The file confirms that a pair (NIP, account) was on the VAT White List on the day the file was generated (the specification's
/// point 8). A check needs that day in the hot store: a day the store doesn't have is a <see cref="WhiteListFlatFileDayNotFoundError"/>,
/// and the verifier never downloads or restores one itself. The ministry publishes a day's file after midnight (Warsaw time) and keeps
/// the last 30 days; a past day can be checked as long as the app keeps it (ADR-0027).
/// </para>
/// <para>
/// An invalid NIP (length, characters, check digit) or an account that isn't 26 digits is a
/// <see cref="OpenUrzednik.Core.Errors.ValidationError{T}"/> of <see cref="string"/> with the value masked, and the store isn't asked. The
/// account's NRB check digits aren't checked: the ministry's own test accounts fail them but are on the list, so a mistyped account
/// isn't an error, it just isn't found (<see cref="WhiteListFlatFileCheckResult.VatStatus"/> is <see langword="null"/>). The NIP and the account never appear unmasked in the library's
/// logs, spans, metrics or errors, and neither does a hash.
/// </para>
/// <para>
/// Minor versions may add methods to this interface (ADR-0029). If you implement it yourself, e.g. as a decorator, a new method breaks
/// your build until you add it; a <c>throw new NotImplementedException();</c> stub is enough for the methods your code doesn't call.
/// Calling and mocking the interface aren't affected.
/// </para>
/// </remarks>
[CallerOnlyInterface]
public interface IWhiteListFlatFileVerifier
{
    /// <summary>
    /// Checks whether a NIP and a bank account are on the White List in the flat file of <paramref name="date"/>: its own hash first,
    /// then, only when that isn't found and the account's bank has masks of virtual accounts, the account through each mask.
    /// </summary>
    /// <param name="nip">The NIP: 10 digits, with or without spaces, hyphens and the <c>PL</c> prefix.</param>
    /// <param name="bankAccount">The account number (NRB): 26 digits, with or without spaces, hyphens and the <c>PL</c> prefix.</param>
    /// <param name="date">The day of the file to check against; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>
    /// The status of the list that holds the pair (<see cref="WhiteListFlatFileCheckResult.VatStatus"/> <see langword="null"/> when the
    /// pair isn't in the file), or: validation errors for an invalid NIP or account (both at once); a
    /// <see cref="WhiteListFlatFileDayNotFoundError"/> when the hot store doesn't have the day; the hot store's own error; a
    /// <see cref="WhiteListFlatFileDateMismatchError"/> or <see cref="WhiteListFlatFileHeaderInvalidError"/> when the store gives back
    /// a day's info that doesn't fit.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="nip"/> or <paramref name="bankAccount"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipBankAccountAsync(string nip, string bankAccount, DateTime date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a NIP is on the White List in the flat file of <paramref name="date"/>, without an account (the file's NIP-only
    /// entries).
    /// </summary>
    /// <param name="nip">The NIP: 10 digits, with or without spaces, hyphens and the <c>PL</c> prefix.</param>
    /// <param name="date">The day of the file to check against; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>
    /// The status of the list that holds the NIP (<see cref="WhiteListFlatFileCheckResult.VatStatus"/> <see langword="null"/> when it
    /// isn't in the file; <see cref="WhiteListFlatFileCheckResult.VirtualAccount"/> is always <see langword="false"/>), or: a validation
    /// error for an invalid NIP; a <see cref="WhiteListFlatFileDayNotFoundError"/> when the hot store doesn't have the day; the hot
    /// store's own error; a <see cref="WhiteListFlatFileDateMismatchError"/> or <see cref="WhiteListFlatFileHeaderInvalidError"/> when the
    /// store gives back a day's info that doesn't fit.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="nip"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipAsync(string nip, DateTime date, CancellationToken cancellationToken = default);
}
