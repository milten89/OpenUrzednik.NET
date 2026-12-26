using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Formats;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The archive format that keeps the ministry's <c>.7z</c> as downloaded (ADR-0027), which can be checked against its
/// <c>.sha512sum</c> again at any time. A restore from it unpacks and decodes the JSON again (about 22 s on .NET 10 against about 0.5 s
/// from <see cref="WhiteListFlatFileBinaryArchiveFormat"/>, the default, #362).
/// </summary>
/// <remarks>
/// The decode recognizes both built-in formats by their first bytes (the 7z signature, the binary file's magic number), so archives
/// kept with <see cref="WhiteListFlatFileBinaryArchiveFormat"/> before stay readable; anything else is a <see cref="SerializationError"/>.
/// <see cref="WhiteListFlatFileRefresher"/> also saves the ministry's originals through this format to its optional second archive
/// store. The format is stateless and thread-safe.
/// </remarks>
public sealed class WhiteListFlatFileMinistryArchiveFormat : IWhiteListFlatFileArchiveFormat
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileMinistryArchiveFormat"/> class.
    /// </summary>
    public WhiteListFlatFileMinistryArchiveFormat() { }

    /// <inheritdoc/>
    /// <remarks>Returns <paramref name="ministryArchive"/> itself, unchanged; <paramref name="day"/> isn't read.</remarks>
    public Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(ministryArchive);

        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<Stream>>(cancellationToken)
            : Task.FromResult(OpenUrzednikResult.Success(ministryArchive));
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stored);

        return StoredArchive.DecodeAsync(stored, cancellationToken);
    }
}
