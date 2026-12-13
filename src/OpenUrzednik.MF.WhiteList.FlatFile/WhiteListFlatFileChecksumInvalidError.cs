using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The ministry's archive has a <c>.sha512sum</c> entry, but it holds no checksum of its JSON: it is empty, longer than 1 KiB, or
/// doesn't start with 128 hex digits. The data can't be verified and isn't used (ADR-0027). It keeps
/// <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/> and carries no details.
/// </summary>
public sealed class WhiteListFlatFileChecksumInvalidError : IntegrityCheckFailedError
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileChecksumInvalidError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    public WhiteListFlatFileChecksumInvalidError(string message)
        : base(message) { }
}
