using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The hot store doesn't have the day a check asked for (ADR-0027). The verifier never restores a day itself: import it (the
/// refresher's restore, or <see cref="IWhiteListFlatFileStore.ImportAsync"/> of a downloaded day) and check again. It is a
/// <see cref="NotFoundError"/>, so <c>is NotFoundError</c> works as for any provider, and it carries the requested day.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednik.Core.Errors.OpenUrzednikError.Metadata"/> holds the day as an ISO 8601 calendar date (<c>"2026-12-13"</c>)
/// under <see cref="DateMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileDayNotFoundError : NotFoundError
{
    /// <summary>The <see cref="OpenUrzednik.Core.Errors.OpenUrzednikError.Metadata"/> key of <see cref="Date"/>, an ISO 8601 date string.</summary>
    public const string DateMetadataKey = "date";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDayNotFoundError"/> class. Only the date part of
    /// <paramref name="date"/> is kept (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="date">The requested day.</param>
    public WhiteListFlatFileDayNotFoundError(string message, DateTime date)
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
