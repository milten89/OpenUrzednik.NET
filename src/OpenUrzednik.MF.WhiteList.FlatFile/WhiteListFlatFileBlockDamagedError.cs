using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A block of the library's binary day file doesn't match its checksum in the file's block table (ADR-0027, #506): the bytes of that
/// block changed after the file was written (a bit error, a torn write, another process). It keeps
/// <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/>, so an
/// <c>is IntegrityCheckFailedError</c> check catches it, and carries the block's offset in the file.
/// </summary>
/// <remarks>
/// <para>
/// A block is 4,096 bytes and starts at a multiple of 4,096 bytes, at or after the header. The check of a whole file (the download
/// client's, and <see cref="WhiteListFlatFileDiskStore"/>'s when a day's block table can't be trusted) reports the first damaged block
/// and refuses the file. <see cref="WhiteListFlatFileDiskStore"/> checks each block the first time a lookup reads it, so with
/// <see cref="WhiteListFlatFileDamagedDay.Keep"/> the error means that the stored day file is partially damaged: only the lookups that
/// read this block fail, and lookups that read the rest of the day still work. A day that <see cref="WhiteListFlatFileRefresher"/>
/// imports from a damaged archive as a last resort (#553) gets the error the same way in both built-in hot stores, and
/// <see cref="WhiteListFlatFileMemoryStore"/> also returns it for a hash that would lie among the hashes of a damaged block, which it
/// leaves out. A disk store that removes or quarantines damaged days refuses to import such a day with the error of its first damaged
/// block.
/// </para>
/// <para><see cref="OpenUrzednikError.Metadata"/> holds the offset under <see cref="OffsetMetadataKey"/>.</para>
/// </remarks>
public sealed class WhiteListFlatFileBlockDamagedError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Offset"/>, a <see cref="long"/>.</summary>
    public const string OffsetMetadataKey = "offset";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileBlockDamagedError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="offset">The offset in bytes of the damaged block's first byte in the day file.</param>
    public WhiteListFlatFileBlockDamagedError(string message, long offset)
        : base(message)
    {
        Offset = offset;
    }

    /// <summary>Gets the offset in bytes of the damaged block's first byte in the day file.</summary>
    public long Offset { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[OffsetMetadataKey] = Offset;
    }
}
