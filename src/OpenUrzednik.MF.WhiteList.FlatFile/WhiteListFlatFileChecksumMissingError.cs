using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The ministry's archive has no checksum of its JSON (no <c>.sha512sum</c> entry, or one without the checksum), so the data can't be
/// verified and isn't used (ADR-0027). It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its
/// <see cref="OpenUrzednikError.Code"/> and carries no details.
/// </summary>
public sealed class WhiteListFlatFileChecksumMissingError : IntegrityCheckFailedError
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileChecksumMissingError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    public WhiteListFlatFileChecksumMissingError(string message)
        : base(message) { }
}
