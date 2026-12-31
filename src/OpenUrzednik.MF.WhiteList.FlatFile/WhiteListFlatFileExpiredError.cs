using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Transport.Http;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The flat-file host answered <c>404 Not Found</c> for a day more than 30 days before today (by the Warsaw calendar): the ministry
/// keeps only the archives of the last 30 days, so it deleted this one (ADR-0027). Retrying won't help; a day kept in an archive store
/// can still be opened with <see cref="WhiteListFlatFileDownloadClient.OpenArchiveAsync(DateTime, Stream, CancellationToken)"/>. It is an <see cref="HttpNotFoundError"/>,
/// so <c>is NotFoundError</c> and the status code work as for any provider, and it carries the requested day.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednikError.Metadata"/> holds the day as an ISO 8601 calendar date (<c>"2026-11-01"</c>) under
/// <see cref="DateMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileExpiredError : HttpNotFoundError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Date"/>, an ISO 8601 date string.</summary>
    public const string DateMetadataKey = "date";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileExpiredError"/> class. Only the date part of
    /// <paramref name="date"/> is kept (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="statusCode">The status code of the HTTP response that caused the error.</param>
    /// <param name="date">The requested day.</param>
    public WhiteListFlatFileExpiredError(string message, HttpStatusCode statusCode, DateTime date)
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
