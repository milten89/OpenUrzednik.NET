using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that downloaded or stored data failed an integrity check: a size, count, date or order that isn't
/// the one the data declares or the caller expects, or a checksum that doesn't match (ADR-0027). It carries no details of its own:
/// <see cref="ChecksumMismatchError"/> carries a checksum's, and a provider's subclass carries its own; every subclass keeps
/// <see cref="ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/>.
/// </summary>
public class IntegrityCheckFailedError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "integrityCheckFailed";

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrityCheckFailedError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    public IntegrityCheckFailedError(string message)
        : base(ErrorCode, message) { }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new IntegrityCheckFailedException(Message);
}
