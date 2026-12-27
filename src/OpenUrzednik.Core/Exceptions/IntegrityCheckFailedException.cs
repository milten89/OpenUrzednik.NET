using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.Core.Exceptions;

/// <summary>
/// Represents an exception that is thrown when downloaded or stored data failed an integrity check. The details (the algorithm, the
/// expected and actual values) are on <see cref="OpenUrzednikException.Error"/>.
/// </summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "An OpenUrzednik exception describes one error condition (ADR-0031): it has the (message) and (message, innerException) constructors, and a parameterless one would create it without that description.")]
public sealed class IntegrityCheckFailedException : OpenUrzednikException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrityCheckFailedException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The error message.</param>
    public IntegrityCheckFailedException(string message)
        : base(IntegrityCheckFailedError.ErrorCode, message) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrityCheckFailedException"/> class with a specified error message and a reference to the inner exception that is the cause of this exception.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The inner exception.</param>
    public IntegrityCheckFailedException(string message, Exception innerException)
        : base(IntegrityCheckFailedError.ErrorCode, message, innerException) { }
}
