using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that the service rejected the request as invalid, for example because a parameter is outside the
/// range the API accepts, whatever the transport (ADR-0031). An HTTP response that caused it makes it an <c>HttpBadRequestError</c> (<c>OpenUrzednik.Transport.Http</c>).
/// </summary>
public class BadRequestError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "badRequest";

    /// <summary>
    /// Initializes a new instance of the <see cref="BadRequestError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error, including the server message if one was returned.</param>
    public BadRequestError(string message)
        : base(ErrorCode, message) { }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new BadRequestException(Message);
}
