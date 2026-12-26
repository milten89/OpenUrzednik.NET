using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that an unknown error has occurred, whatever the transport (ADR-0031).
/// An HTTP response with an unexpected status makes it an <c>HttpUnknownError</c> (<c>OpenUrzednik.Transport.Http</c>).
/// </summary>
public class UnknownError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "unknown";

    /// <summary>
    /// Initializes a new instance of the <see cref="UnknownError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    public UnknownError(string message)
        : base(ErrorCode, message) { }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new UnknownException(Message);
}
