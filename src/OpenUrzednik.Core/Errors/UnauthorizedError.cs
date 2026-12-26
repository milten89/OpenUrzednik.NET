using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that the user is unauthorized to perform the requested action, whatever the transport (ADR-0031).
/// An HTTP response that caused it makes it an <c>HttpUnauthorizedError</c> (<c>OpenUrzednik.Transport.Http</c>).
/// </summary>
public class UnauthorizedError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "unauthorized";

    /// <summary>
    /// Initializes a new instance of the <see cref="UnauthorizedError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    public UnauthorizedError(string message)
        : base(ErrorCode, message) { }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new UnauthorizedException(Message);
}
