namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The answer of a flat-file check (<see cref="IWhiteListFlatFileVerifier"/>, ADR-0027): the VAT status of the list that holds the
/// NIP (and account), whether it matched through a mask of virtual accounts, and the day of the file that answered.
/// </summary>
/// <param name="VatStatus">
/// <see cref="MF.WhiteList.VatStatus.Active"/> or <see cref="MF.WhiteList.VatStatus.Exempt"/> for the list that matched;
/// <see langword="null"/> when the pair (or the NIP) isn't in the file. Never <see cref="MF.WhiteList.VatStatus.NotRegistered"/>,
/// which the file doesn't hold.
/// </param>
/// <param name="VirtualAccount"><see langword="true"/> when the account matched through a mask of virtual accounts (<c>maski</c>),
/// not by its own hash; always <see langword="false"/> for a NIP-only check.</param>
/// <param name="FileDate">The day of the file that answered (midnight, <see cref="DateTimeKind.Unspecified"/>).</param>
/// <remarks>
/// The result carries no hash: a hash can be recomputed from the date, the NIP and the account, so it proves nothing on its own. What
/// a check is shown with (the ministry's FAQ, ADR-0027's Evidence) is a faithful copy of the day's file and the app's own record of
/// the check, with this date and status. The library gives no legal advice.
/// </remarks>
public sealed record WhiteListFlatFileCheckResult(VatStatus? VatStatus, bool VirtualAccount, DateTime FileDate);
