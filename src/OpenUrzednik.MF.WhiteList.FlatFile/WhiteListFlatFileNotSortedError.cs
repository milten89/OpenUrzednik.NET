using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// A list of the flat file isn't strictly ascending (ADR-0027): a hash isn't greater than the one before it, so the list is unsorted
/// or holds a duplicate, and a binary search over it would miss hashes it holds. Found in the ministry's JSON or in the library's
/// binary day file. It keeps <see cref="IntegrityCheckFailedError.ErrorCode"/> as its <see cref="OpenUrzednikError.Code"/> and
/// carries the list and the position, never the hash.
/// </summary>
/// <remarks>
/// <see cref="OpenUrzednikError.Metadata"/> holds the list by name (<c>"Active"</c> or <c>"Exempt"</c>) under
/// <see cref="ListMetadataKey"/> and the position under <see cref="IndexMetadataKey"/>.
/// </remarks>
public sealed class WhiteListFlatFileNotSortedError : IntegrityCheckFailedError
{
    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="List"/>, the enum value's name.</summary>
    public const string ListMetadataKey = "list";

    /// <summary>The <see cref="OpenUrzednikError.Metadata"/> key of <see cref="Index"/>, a <see cref="long"/>.</summary>
    public const string IndexMetadataKey = "index";

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileNotSortedError"/> class.
    /// </summary>
    /// <param name="message">The message associated with the error.</param>
    /// <param name="list">The list out of order: <see cref="WhiteListFlatFileList.Active"/> or <see cref="WhiteListFlatFileList.Exempt"/>.</param>
    /// <param name="index">The zero-based position of the first hash that isn't greater than the one before it.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="list"/> is neither <see cref="WhiteListFlatFileList.Active"/> nor
    /// <see cref="WhiteListFlatFileList.Exempt"/>.</exception>
    public WhiteListFlatFileNotSortedError(string message, WhiteListFlatFileList list, long index)
        : base(message)
    {
        if (list != WhiteListFlatFileList.Active && list != WhiteListFlatFileList.Exempt)
            throw new ArgumentOutOfRangeException(nameof(list), list, "The list must be Active or Exempt.");

        List = list;
        Index = index;
    }

    /// <summary>Gets the list out of order: <see cref="WhiteListFlatFileList.Active"/> or <see cref="WhiteListFlatFileList.Exempt"/>.</summary>
    public WhiteListFlatFileList List { get; }

    /// <summary>Gets the zero-based position of the first hash that isn't greater than the one before it.</summary>
    public long Index { get; }

    /// <inheritdoc />
    protected override void CollectMetadata(IDictionary<string, object?> metadata)
    {
        // Stryker disable once Statement : equivalent, IntegrityCheckFailedError adds no metadata; the call keeps a later base key
        base.CollectMetadata(metadata);
        metadata[ListMetadataKey] = List.ToString();
        metadata[IndexMetadataKey] = Index;
    }
}
