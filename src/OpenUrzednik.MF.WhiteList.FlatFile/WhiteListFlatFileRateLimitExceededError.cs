using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Transport.Http;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The flat-file host answered <c>429 Too Many Requests</c>: downloads from this address are limited, and a block is lifted about
/// midnight (point 7 of the specification, ADR-0027). It is an <see cref="HttpRateLimitExceededError"/>, so
/// <c>is RateLimitExceededError</c>, the status code and <see cref="RateLimitExceededError.RetryAfter"/> work as for any provider.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RateLimitExceededError.RetryAfter"/> is the server's <c>Retry-After</c> when the response has one, and
/// <see cref="RetryAfterEstimated"/> is then <see langword="false"/>. Otherwise the client sets it to the time until the next midnight in
/// Warsaw and <see cref="RetryAfterEstimated"/> is <see langword="true"/>: an estimate, not a contract, resting on the ministry's
/// statement that a block is lifted "około godziny 24:00". The ministry publishes no thresholds.
/// </para>
/// <para>
/// <see cref="OpenUrzednikError.Metadata"/> holds <see cref="RetryAfterEstimated"/> as a <see cref="bool"/> under
/// <see cref="RetryAfterEstimatedMetadataKey"/>.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileRateLimitExceededError : HttpRateLimitExceededError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="RetryAfterEstimated"/>, a <see cref="bool"/>.</summary>
    public const string RetryAfterEstimatedMetadataKey = "retryAfterEstimated";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileRateLimitExceededError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="retryAfter">How long to wait before retrying: the response's <c>Retry-After</c>, or the estimate described on the type.</param>
    /// <param name="statusCode">The status code of the HTTP response that caused the error.</param>
    /// <param name="retryAfterEstimated">Whether <paramref name="retryAfter"/> is the client's estimate rather than the server's <c>Retry-After</c>.</param>
    public WhiteListFlatFileRateLimitExceededError(string message, TimeSpan? retryAfter, HttpStatusCode statusCode, bool retryAfterEstimated)
        : base(message, retryAfter, statusCode)
    {
        RetryAfterEstimated = retryAfterEstimated;
    }

    /// <summary>
    /// Gets whether <see cref="RateLimitExceededError.RetryAfter"/> is the client's estimate (the time until midnight in Warsaw), because
    /// the response had no <c>Retry-After</c>.
    /// </summary>
    public bool RetryAfterEstimated { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        base.CollectMetadata(metadata);
        metadata[RetryAfterEstimatedMetadataKey] = RetryAfterEstimated;
    }
}
