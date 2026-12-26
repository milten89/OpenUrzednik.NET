using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.Core.Exceptions;

/// <summary>
/// Represents an exception that is thrown when the rate limit has been exceeded.
/// </summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Its constructors take the message and the Retry-After delay, with or without an inner exception; the standard (), (message) and (message, innerException) constructors would create it without the delay that RateLimitExceededError carries (ADR-0002).")]
public sealed class RateLimitExceededException : OpenUrzednikException
{
    /// <summary>
    /// How long to wait before retrying, from the response's <c>Retry-After</c> header; <see langword="null"/> when the server didn't say.
    /// A date in the header is converted to a delay from the response's <c>Date</c> header (or now), so a past date gives a negative value.
    /// </summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimitExceededException"/> class with a specified error message.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="retryAfter">Delay between next request</param>
    public RateLimitExceededException(string message, TimeSpan? retryAfter)
        : base(RateLimitExceededError.ErrorCode, message)
    {
        RetryAfter = retryAfter;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimitExceededException"/> class with a specified error message and a reference to the inner exception that is the cause of this exception.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="retryAfter">Delay between next request</param>
    /// <param name="innerException">The inner exception.</param>
    public RateLimitExceededException(string message, TimeSpan? retryAfter, Exception innerException)
        : base(RateLimitExceededError.ErrorCode, message, innerException)
    {
        RetryAfter = retryAfter;
    }
}
