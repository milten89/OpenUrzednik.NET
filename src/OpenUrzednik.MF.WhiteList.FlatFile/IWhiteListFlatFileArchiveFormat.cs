using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What the cold cache keeps of a day (ADR-0027), independent of where an <see cref="IWhiteListFlatFileArchiveStore"/> keeps it: an
/// encode before the archive store saves a day, and a decode that turns the stored bytes back into a
/// <see cref="WhiteListFlatFileArchiveContent"/> the download client can open and check. The library has two:
/// <see cref="WhiteListFlatFileBinaryArchiveFormat"/> (the default, the library's binary day file) and
/// <see cref="WhiteListFlatFileMinistryArchiveFormat"/> (the ministry's <c>.7z</c> as downloaded); an app's own format adds a
/// container, encryption or compression of its own.
/// </summary>
/// <remarks>
/// <para>
/// A decode returns one of the two contents, so a day is still built and verified only by <see cref="WhiteListFlatFileDownloadClient"/>
/// (<see cref="WhiteListFlatFileDownloadClient.OpenArchiveAsync(DateTime, Stream, CancellationToken)"/> for the <c>.7z</c>, <see cref="WhiteListFlatFileDownloadClient.OpenBinaryAsync"/>
/// for the binary day file). Failures are results (ADR-0031): stored bytes the format doesn't recognize are a
/// <see cref="SerializationError"/>. Only caller cancellation and <see langword="null"/> arguments throw (synchronously); the built-in
/// formats also let an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the app's own file system propagate.
/// </para>
/// <para>
/// This contract is frozen once released (ADR-0029): a new capability comes as a new interface that the library checks with
/// <c>is</c>.
/// </para>
/// </remarks>
public interface IWhiteListFlatFileArchiveFormat
{
    /// <summary>
    /// Turns a verified day into the bytes the cold cache keeps, before the archive store saves them.
    /// </summary>
    /// <param name="day">The verified, decoded day; the caller still disposes it.</param>
    /// <param name="ministryArchive">The ministry's verified <c>.7z</c> as downloaded, read from its current position (its start) to its
    /// end. The caller still disposes it.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>A readable stream of the bytes to keep, which the caller disposes after the save (it may be
    /// <paramref name="ministryArchive"/> itself), or the format's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="day"/> or <paramref name="ministryArchive"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<Stream>> EncodeAsync(WhiteListFlatFileDay day, Stream ministryArchive, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns the bytes an archive store returned back into a content the download client can open.
    /// </summary>
    /// <param name="day">The day the archive was saved for; only its date part is used.</param>
    /// <param name="stored">What <see cref="IWhiteListFlatFileArchiveStore.OpenAsync"/> returned, from its start. It stays the caller's:
    /// the caller disposes it after the content, and the content may read from it until then.</param>
    /// <param name="cancellationToken">Cancels the decoding.</param>
    /// <returns>The content (the caller disposes it), a <see cref="SerializationError"/> for bytes the format doesn't recognize, or the
    /// format's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stored"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileArchiveContent>> DecodeAsync(DateTime day, Stream stored, CancellationToken cancellationToken = default);
}
