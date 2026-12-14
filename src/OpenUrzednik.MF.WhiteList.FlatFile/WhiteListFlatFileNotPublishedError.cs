using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Transport.Http;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The flat-file host answered <c>404 Not Found</c> for today's or tomorrow's archive (by the Warsaw calendar): the day isn't published
/// yet (ADR-0027). The ministry generates a day's archive the evening before and publishes it after midnight, so try again later. It is
/// an <see cref="HttpNotFoundError"/>, so <c>is NotFoundError</c> and the status code work as for any provider, and it carries the
/// requested day.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednikError.Metadata"/> holds the day as an ISO 8601 calendar date (<c>"2026-12-13"</c>) under
/// <see cref="DateMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileNotPublishedError : HttpNotFoundError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Date"/>, an ISO 8601 date string.</summary>
    public const string DateMetadataKey = "date";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileNotPublishedError"/> class. Only the date part of
    /// <paramref name="date"/> is kept (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="statusCode">The status code of the HTTP response that caused the error.</param>
    /// <param name="date">The requested day.</param>
    public WhiteListFlatFileNotPublishedError(string message, HttpStatusCode statusCode, DateTime date)
        : base(message, statusCode)
    {
        Date = DateOnly.FromDateTime(date).ToPublicDate();
    }

    /// <summary>Gets the requested day (midnight, <see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime Date { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        base.CollectMetadata(metadata);
        metadata[DateMetadataKey] = DateOnly.FromDateTime(Date).ToIso8601String();
    }
}
