using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The library's binary day file isn't as long as the counts in its header say (ADR-0027): it was cut short or has bytes appended.
/// It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/> and carries the counts and
/// both lengths.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednikError.Metadata"/> holds the counts and lengths as numbers under <see cref="ActiveCountMetadataKey"/>,
/// <see cref="ExemptCountMetadataKey"/>, <see cref="MaskCountMetadataKey"/>, <see cref="ExpectedLengthMetadataKey"/> and
/// <see cref="ActualLengthMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileCountMismatchError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ActiveCount"/>, a <see cref="long"/>.</summary>
    public const string ActiveCountMetadataKey = "activeCount";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ExemptCount"/>, a <see cref="long"/>.</summary>
    public const string ExemptCountMetadataKey = "exemptCount";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="MaskCount"/>, an <see cref="int"/>.</summary>
    public const string MaskCountMetadataKey = "maskCount";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ExpectedLength"/>, a <see cref="long"/>.</summary>
    public const string ExpectedLengthMetadataKey = "expectedLength";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="ActualLength"/>, a <see cref="long"/>.</summary>
    public const string ActualLengthMetadataKey = "actualLength";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileCountMismatchError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="activeCount">The number of hashes of active taxpayers the header declares.</param>
    /// <param name="exemptCount">The number of hashes of exempt taxpayers the header declares.</param>
    /// <param name="maskCount">The number of masks the header declares.</param>
    /// <param name="expectedLength">The file length in bytes the header gives.</param>
    /// <param name="actualLength">The file's actual length in bytes.</param>
    public WhiteListFlatFileCountMismatchError(string message, long activeCount, long exemptCount, int maskCount, long expectedLength, long actualLength)
        : base(message)
    {
        ActiveCount = activeCount;
        ExemptCount = exemptCount;
        MaskCount = maskCount;
        ExpectedLength = expectedLength;
        ActualLength = actualLength;
    }

    /// <summary>Gets the number of hashes of active taxpayers the header declares.</summary>
    public long ActiveCount { get; }

    /// <summary>Gets the number of hashes of exempt taxpayers the header declares.</summary>
    public long ExemptCount { get; }

    /// <summary>Gets the number of masks the header declares.</summary>
    public int MaskCount { get; }

    /// <summary>Gets the file length in bytes the header gives.</summary>
    public long ExpectedLength { get; }

    /// <summary>Gets the file's actual length in bytes.</summary>
    public long ActualLength { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[ActiveCountMetadataKey] = ActiveCount;
        metadata[ExemptCountMetadataKey] = ExemptCount;
        metadata[MaskCountMetadataKey] = MaskCount;
        metadata[ExpectedLengthMetadataKey] = ExpectedLength;
        metadata[ActualLengthMetadataKey] = ActualLength;
    }
}
