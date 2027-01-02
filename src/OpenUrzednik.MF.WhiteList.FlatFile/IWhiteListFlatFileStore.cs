using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The hot store of the flat file (ADR-0027): keeps whole days for the checks of <see cref="WhiteListFlatFileVerifier"/>. A store sees
/// only <see cref="WhiteListFlatFileHash"/> values and the day's <see cref="WhiteListFlatFileDayInfo"/>, never a NIP, an account, the
/// JSON or hex. The library has two: <see cref="WhiteListFlatFileDiskStore"/> (the default) and <see cref="WhiteListFlatFileMemoryStore"/>;
/// a store package keeps the days elsewhere (a database, a cache).
/// </summary>
/// <remarks>
/// <para>
/// Every method returns its failures as results (ADR-0031): a store that keeps its data elsewhere maps its own library's exceptions to
/// the library's error types (a connection failure to <see cref="ConnectionFailedError"/>, a timeout to <see cref="RequestTimeoutError"/>,
/// …). A day the store doesn't have is a <see cref="NotFoundError"/>. Only caller cancellation and <see langword="null"/> arguments throw
/// (synchronously, before the task exists), plus <see cref="FindAsync"/>'s empty list of hashes, a programmer error; an argument that
/// fails a format or range check is a returned <see cref="ValidationError"/>. The built-in stores also let an <see cref="IOException"/>
/// or <see cref="UnauthorizedAccessException"/> of the app's own file system propagate (a full disk, missing permissions), as each of
/// their methods documents.
/// </para>
/// <para>
/// Days are compared by their date only: the time of day and <see cref="DateTime.Kind"/> of a <see cref="DateTime"/> are ignored.
/// </para>
/// <para>
/// This contract is frozen once released (ADR-0029): a new capability comes as a new interface that the library checks with
/// <c>is</c>.
/// </para>
/// </remarks>
public interface IWhiteListFlatFileStore
{
    /// <summary>
    /// Imports a verified day, copying what the store needs through <see cref="WhiteListFlatFileDay.OpenActive"/> and
    /// <see cref="WhiteListFlatFileDay.OpenExempt"/>. Importing a day the store already has keeps the stored day and returns success:
    /// the ministry publishes one file per day, so it is the same day again (to store a day anew, delete it first, or use
    /// <see cref="IWhiteListFlatFileReplaceableStore"/> when the store has it). Until the import
    /// succeeds, the store keeps what it had.
    /// </summary>
    /// <param name="day">The day; the caller still disposes it.</param>
    /// <param name="cancellationToken">Cancels the import; the store then keeps what it had.</param>
    /// <returns>Success, or the store's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="day"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the info of a day the store has: its date, number of rounds, masks and counts.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The day's info, a <see cref="NotFoundError"/> when the store doesn't have the day, or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks the candidates of one lookup up in a day, in their order: each in the active list first, then in the exempt list. The
    /// lowest candidate either list holds wins.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="hashes">The candidates, at least one: the exact hash alone, or the mask candidates of a virtual account.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The lowest matching candidate and its list (<see cref="WhiteListFlatFileMatch.Active"/>,
    /// <see cref="WhiteListFlatFileMatch.Exempt"/>), <see cref="WhiteListFlatFileMatch.None"/> when no candidate is in the day, a
    /// <see cref="NotFoundError"/> when the store doesn't have the day, or the store's error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hashes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hashes"/> is empty: a lookup has at least one candidate, so an empty list is a
    /// programmer error (the maintainer's decision of 23.12.2026, ADR-0027).</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the days the store has, oldest first (midnight, <see cref="DateTimeKind.Unspecified"/>).
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The days (empty when the store has none), or the store's error.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a day. A lookup already running on the day finishes on it.
    /// </summary>
    /// <param name="day">The day; only its date part is used.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// Success; a <see cref="NotFoundError"/> when the store doesn't have the day (the maintainer's decision of 23.12.2026, ADR-0027);
    /// or the store's error. Two processes that share one store (e.g. two disk stores on one directory) can both try to delete a day:
    /// the second gets the <see cref="NotFoundError"/> and should treat the day as already deleted.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default);
}
