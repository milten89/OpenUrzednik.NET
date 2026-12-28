using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// An archive store doesn't have the archive of the requested day, or no previous archive of it (ADR-0027).
/// <see cref="WhiteListFlatFileDiskArchiveStore"/> returns it, and so does <see cref="WhiteListFlatFileRefresher.RestoreAsync"/> when
/// that store is the cold cache and lacks the day; another <see cref="IWhiteListFlatFileArchiveStore"/> may return it or a plain
/// <see cref="NotFoundError"/>. It is a <see cref="NotFoundError"/>, so <c>is NotFoundError</c> works for every archive store, and it
/// carries the requested day.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednik.Core.Errors.OpenUrzednikError.Metadata"/> holds the day as an ISO 8601 calendar date (<c>"2026-12-13"</c>)
/// under <see cref="DateMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileArchiveNotFoundError : NotFoundError
{
    /// <summary>The <see cref="OpenUrzednik.Core.Errors.OpenUrzednikError.Metadata"/> key of <see cref="Date"/>, an ISO 8601 date string.</summary>
    public const string DateMetadataKey = "date";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileArchiveNotFoundError"/> class. Only the date part of
    /// <paramref name="date"/> is kept (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="date">The requested day.</param>
    public WhiteListFlatFileArchiveNotFoundError(string message, DateTime date)
        : base(message)
    {
        Date = DateOnly.FromDateTime(date).ToPublicDate();
    }

    /// <summary>Gets the requested day (midnight, <see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime Date { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, NotFoundError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[DateMetadataKey] = DateOnly.FromDateTime(Date).ToIso8601String();
    }
}
