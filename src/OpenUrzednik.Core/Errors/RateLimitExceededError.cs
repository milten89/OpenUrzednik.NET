using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core.Errors;

/// <summary>
/// Represents an error indicating that the rate limit has been exceeded, whatever the transport (ADR-0031).
/// An HTTP response that caused it makes it an <c>HttpRateLimitExceededError</c> (<c>OpenUrzednik.Transport.Http</c>).
/// </summary>
public class RateLimitExceededError : OpenUrzednikError
{
    /// <summary>The <see cref="OpenUrzednikError.Code"/> of this error.</summary>
    public const string ErrorCode = "rateLimitExceeded";

    /// <summary>
    /// The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="RetryAfter"/> as an ISO 8601 duration (e.g. <c>"PT30S"</c>; always
    /// present, <see langword="null"/> when the service didn't say).
    /// </summary>
    public const string RetryAfterDurationMetadataKey = "retryAfterDuration";

    /// <summary>
    /// How long to wait before retrying; <see langword="null"/> when the service didn't say. From HTTP, it is the response's
    /// <c>Retry-After</c> header: a date in the header is converted to a delay from the response's <c>Date</c> header (or now),
    /// so a past date gives a negative value.
    /// </summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimitExceededError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="retryAfter">How long to wait before retrying, if the service said so.</param>
    public RateLimitExceededError(string message, TimeSpan? retryAfter)
        : base(ErrorCode, message)
    {
        RetryAfter = retryAfter;
    }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, OpenUrzednikError.CollectMetadata adds nothing; the call keeps a later base key
        base.CollectMetadata(metadata);
        var retryAfter = RetryAfter;
        metadata[RetryAfterDurationMetadataKey] = retryAfter.HasValue ? MetadataValue.FormatDuration(retryAfter.Value) : null;
    }

    /// <inheritdoc />
    protected override OpenUrzednikException CreateException()
        => new RateLimitExceededException(Message, RetryAfter);
}
