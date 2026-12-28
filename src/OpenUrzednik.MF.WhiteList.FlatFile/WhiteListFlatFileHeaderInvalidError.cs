using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The library's binary day file has a header, or a section its header describes, that this version can't accept (ADR-0027): not a
/// binary day file, another format version, a value out of range, sections that don't follow each other, or an index or masks that
/// don't match the file. It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/>,
/// and <see cref="Field"/> names what is wrong.
/// </summary>
/// <remarks>
/// <see cref="Field"/> is one of <c>"magic"</c>, <c>"version"</c>, <c>"headerLength"</c>, <c>"date"</c>,
/// <c>"transformationCount"</c>, <c>"activeCount"</c>, <c>"exemptCount"</c>, <c>"maskCount"</c>, <c>"maskLength"</c>,
/// <c>"offsets"</c>, <c>"fileLength"</c>, <c>"blockSize"</c>, <c>"blockCount"</c> (the block table's, #506), <c>"reserved"</c> (the
/// header's unused bytes aren't zero), <c>"padding"</c> (the bytes between the masks and the block table aren't zero), <c>"activeIndex"</c>,
/// <c>"exemptIndex"</c> and <c>"masks"</c>; a later version may add values. <see cref="OpenUrzednikError.Metadata"/> holds it under
/// <see cref="FieldMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileHeaderInvalidError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Field"/>, a <see cref="string"/>.</summary>
    public const string FieldMetadataKey = "field";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileHeaderInvalidError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="field">The header field or section that is invalid.</param>
    /// <exception cref="ArgumentNullException"><paramref name="field"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileHeaderInvalidError(string message, string field)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(field);

        Field = field;
    }

    /// <summary>Gets the header field or section that is invalid, e.g. <c>"magic"</c> or <c>"activeIndex"</c>.</summary>
    public string Field { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[FieldMetadataKey] = Field;
    }
}
