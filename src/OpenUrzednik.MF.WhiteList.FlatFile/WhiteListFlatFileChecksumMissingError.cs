using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The ministry's archive has no <c>.sha512sum</c> entry, so its JSON can't be verified and isn't used (ADR-0027); an entry that holds
/// no checksum is a <see cref="WhiteListFlatFileChecksumInvalidError"/>. It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as
/// its <see cref="OpenUrzednikError.Code"/> and carries no details. An archive of the JSON alone has another layout than the ministry's
/// (#576), so by default it fails as a <see cref="SerializationError"/> first; this error comes for it only with
/// <see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/> set.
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
