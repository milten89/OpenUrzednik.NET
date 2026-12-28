using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The cold cache of the flat file (ADR-0027): keeps one archive per day, the bytes an <see cref="IWhiteListFlatFileArchiveFormat"/>
/// encoded, unchanged, so <see cref="WhiteListFlatFileRefresher"/> can restore a day into the hot store without downloading it again,
/// and after a <see cref="ReplaceAsync"/> the day's previous archive.
/// The library has one, <see cref="WhiteListFlatFileDiskArchiveStore"/>; a store package keeps the archives elsewhere (object storage,
/// a database).
/// </summary>
/// <remarks>
/// <para>
/// A store never needs to understand or seek the archives: what <see cref="OpenAsync"/> returns is copied by the download client
/// before use. Every method returns its failures as results (ADR-0031), as <see cref="IWhiteListFlatFileStore"/>'s do: a store that
/// keeps its data elsewhere maps its own library's exceptions to the library's error types (a connection failure to
/// <see cref="ConnectionFailedError"/>, a timeout to <see cref="RequestTimeoutError"/>, …). A day the store doesn't have is a
/// <see cref="NotFoundError"/> (the built-in store's is a <see cref="WhiteListFlatFileArchiveNotFoundError"/>, with the day). Only caller cancellation and <see langword="null"/> or unreadable arguments throw (synchronously,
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
    /// <paramref name="archive"/>: the ministry publishes one file per day, so it is the same day again (to store a day anew, replace it
    /// with <see cref="ReplaceAsync"/>). Until the save succeeds, the store keeps what it had.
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
    /// Replaces the archive of a day, e.g. one that failed its check with a verified download: the archive the store had becomes the
    /// day's previous archive (see <see cref="OpenPreviousAsync"/>), and an older previous archive goes, only once the new archive is in
    /// place. A day the store doesn't have is saved as <see cref="SaveAsync"/> saves it, without a previous archive. Until the replace
    /// succeeds, the day keeps its last good archive: <see cref="OpenAsync"/> returns the old archive or the new one, never a partial
    /// one, and <see cref="OpenPreviousAsync"/> the one before it.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="archive">The bytes to keep, read from the current position to the end. The caller still disposes it.</param>
    /// <param name="cancellationToken">Cancels the replace; the store then keeps what it had.</param>
    /// <returns>Success, or the store's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="archive"/> isn't readable.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> ReplaceAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default);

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
    /// Opens the previous archive of a day, the one the day's last <see cref="ReplaceAsync"/> replaced, for reading.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A readable stream of the stored bytes, from their start (the caller disposes it; it need not support seeking), a
    /// <see cref="NotFoundError"/> when the store has no previous archive of the day, or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<Stream>> OpenPreviousAsync(DateTime day, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the days the store has an archive of, oldest first: each day (midnight, <see cref="DateTimeKind.Unspecified"/>) with the
    /// length of what the store keeps for it, the archive and its previous archive together.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>One entry per day (empty when the store has none), or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListDaysAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the archive of a day and its previous archive. A reader that opened one before keeps reading what it opened.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a <see cref="NotFoundError"/> when the store has nothing of the day (two processes that share a store can both
    /// delete a day: the second should treat it as already deleted); or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default);
}
