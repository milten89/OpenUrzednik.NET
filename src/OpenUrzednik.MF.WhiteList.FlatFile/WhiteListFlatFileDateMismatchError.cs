using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A flat file holds another day than the one the caller asked for (ADR-0027): the date in the JSON's header
/// (<c>dataGenerowaniaDanych</c>) or in the binary day file's header. It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/>
/// as its <see cref="OpenUrzednikError.Code"/> and carries both dates.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednikError.Metadata"/> holds the dates as ISO 8601 calendar dates (<c>"2026-12-12"</c>) under
/// <see cref="ExpectedDateMetadataKey"/> and <see cref="ActualDateMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileDateMismatchError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ExpectedDate"/>, an ISO 8601 date string.</summary>
    public const string ExpectedDateMetadataKey = "expectedDate";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ActualDate"/>, an ISO 8601 date string.</summary>
    public const string ActualDateMetadataKey = "actualDate";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDateMismatchError"/> class. Only the date part of each value is
    /// kept (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="actualDate">The day the file holds.</param>
    public WhiteListFlatFileDateMismatchError(string message, DateTime expectedDate, DateTime actualDate)
        : base(message)
    {
        ExpectedDate = DateOnly.FromDateTime(expectedDate).ToPublicDate();
        ActualDate = DateOnly.FromDateTime(actualDate).ToPublicDate();
    }

    /// <summary>Gets the day the caller asked for (midnight, <see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime ExpectedDate { get; }

    /// <summary>Gets the day the file holds (midnight, <see cref="DateTimeKind.Unspecified"/>).</summary>
    public DateTime ActualDate { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[ExpectedDateMetadataKey] = DateOnly.FromDateTime(ExpectedDate).ToIso8601String();
        metadata[ActualDateMetadataKey] = DateOnly.FromDateTime(ActualDate).ToIso8601String();
    }
}
