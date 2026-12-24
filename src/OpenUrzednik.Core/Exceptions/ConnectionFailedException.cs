using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.Core.Exceptions;

/// <summary>
/// Represents an exception that is thrown when the service could not be reached or the connection broke.
/// </summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "An OpenUrzednik exception describes one error condition (ADR-0002): it has the (message) and (message, innerException) constructors, and a parameterless one would create it without that description.")]
public sealed class ConnectionFailedException : OpenUrzednikException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionFailedException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The error message.</param>
    public ConnectionFailedException(string message)
        : base(ConnectionFailedError.ErrorCode, message) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionFailedException"/> class with a specified error message and a reference to the inner exception that is the cause of this exception.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ConnectionFailedException(string message, Exception innerException)
        : base(ConnectionFailedError.ErrorCode, message, innerException) { }
}
