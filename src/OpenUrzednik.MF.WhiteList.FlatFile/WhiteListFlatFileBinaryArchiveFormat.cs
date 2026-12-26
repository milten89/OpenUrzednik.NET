using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.MF.WhiteList.FlatFile.Formats;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The default archive format (ADR-0027): the cold cache keeps the library's binary day file, the file the download client decodes a
/// day into and <see cref="WhiteListFlatFileDiskStore"/> keeps, with its checksum in the header. A restore skips unpacking and decoding
/// the JSON (about 0.5 s against about 22 s from the <c>.7z</c> on .NET 10, #362), and the file is about 5% smaller than the
/// <c>.7z</c>.
/// </summary>
/// <remarks>
/// The decode recognizes both built-in formats by their first bytes (the binary file's magic number, the 7z signature), so archives
/// kept with <see cref="WhiteListFlatFileMinistryArchiveFormat"/> before stay readable; anything else is a <see cref="SerializationError"/>.
/// The binary day file is checked against its own checksum on a restore, not against the ministry's <c>.sha512sum</c>: keep the
/// ministry's originals too with a second archive store (see <see cref="WhiteListFlatFileRefresher"/>). The format is stateless and
/// thread-safe.
/// </remarks>
public sealed class WhiteListFlatFileBinaryArchiveFormat : IWhiteListFlatFileArchiveFormat
{
    // As the download client's work files: large enough for sequential reads, small enough to stay off the large object heap.
    private const int BufferSize = 81_920;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileBinaryArchiveFormat"/> class.
    /// </summary>
    public WhiteListFlatFileBinaryArchiveFormat() { }

    /// <inheritdoc/>
    /// <remarks>Returns the day's binary day file, opened for reading; <paramref name="ministryArchive"/> isn't read.</remarks>
    /// <exception cref="ObjectDisposedException"><paramref name="day"/> was disposed.</exception>
    /// <exception cref="IOException">The day's file can't be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file.</exception>
    public Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(ministryArchive);
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<Stream>>(cancellationToken);

        day.ThrowIfDisposed();

        // Shared for reading and deleting: a store may rename the day's file into place while the copy is read. The result hands the
        // stream to the caller, who disposes it.
        using var guard = new DisposeGuard<Stream>(new FileStream(day.CurrentPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan));
        var encoded = OpenUrzednikResult.Success(guard.Value);
        guard.Release();
        return Task.FromResult(encoded);
    }

    /// <inheritdoc/>
    public Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stored);

        return StoredArchive.DecodeAsync(stored, cancellationToken);
    }
}
