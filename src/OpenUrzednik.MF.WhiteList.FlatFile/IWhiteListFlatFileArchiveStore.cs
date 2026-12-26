using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The cold cache of the flat file (ADR-0027): keeps one archive per day, the bytes an <see cref="IWhiteListFlatFileArchiveFormat"/>
/// encoded, unchanged, so <see cref="WhiteListFlatFileRefresher"/> can restore a day into the hot store without downloading it again.
/// The library has one, <see cref="WhiteListFlatFileDiskArchiveStore"/>; a store package keeps the archives elsewhere (object storage,
/// a database).
/// </summary>
/// <remarks>
/// <para>
/// A store never needs to understand or seek the archives: what <see cref="OpenAsync"/> returns is copied by the download client
/// before use. Every method returns its failures as results (ADR-0031), as <see cref="IWhiteListFlatFileStore"/>'s do: a store that
/// keeps its data elsewhere maps its own library's exceptions to the library's error types (a connection failure to
/// <see cref="ConnectionFailedError"/>, a timeout to <see cref="RequestTimeoutError"/>, …). A day the store doesn't have is a
/// <see cref="NotFoundError"/>. Only caller cancellation and <see langword="null"/> or unreadable arguments throw (synchronously,
/// before the task exists); the built-in store also lets an <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>
/// of the app's own file system propagate (a full disk, missing permissions), as each of its methods documents.
/// </para>
/// <para>
/// Days are compared by their date only: the time of day and <see cref="DateTime.Kind"/> of a <see cref="DateTime"/> are ignored.
/// </para>
/// <para>
/// This contract is frozen once released (ADR-0029): a new capability comes as a new interface that the library checks with
/// <c>is</c>.
/// </para>
/// </remarks>
public interface IWhiteListFlatFileArchiveStore
{
    /// <summary>
    /// Saves the archive of a day. Saving a day the store already has keeps the stored archive and returns success without reading
    /// <paramref name="archive"/>: the ministry publishes one file per day, so it is the same day again (to save a day anew, delete it
    /// first). Until the save succeeds, the store keeps what it had.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="archive">The bytes to keep, read from the current position to the end. The caller still disposes it.</param>
    /// <param name="cancellationToken">Cancels the save; the store then keeps what it had.</param>
    /// <returns>Success, or the store's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="archive"/> isn't readable.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the archive of a day for reading.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A readable stream of the stored bytes, from their start (the caller disposes it; it need not support seeking), a
    /// <see cref="NotFoundError"/> when the store doesn't have the day, or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the archives the store has, oldest first: each day (midnight, <see cref="DateTimeKind.Unspecified"/>) with its length.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The archives (empty when the store has none), or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the archive of a day. A reader that opened it before keeps reading what it opened.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a <see cref="NotFoundError"/> when the store doesn't have the day (two processes that share a store can both
    /// delete a day: the second should treat it as already deleted); or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> DeleteAsync(DateTime day, CancellationToken cancellationToken = default);
}
