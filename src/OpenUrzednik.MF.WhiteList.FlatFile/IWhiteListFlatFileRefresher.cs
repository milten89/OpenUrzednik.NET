using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Keeps the hot store and the cold cache of the MF White List flat file up to date (ADR-0027): brings a day into the hot store and
/// applies the limits, brings a past day back from the cold cache, or repairs a damaged day of the hot store. <see cref="WhiteListFlatFileRefresher"/> implements it; depend on
/// the interface to mock the refresher in a scheduler's or an app's tests.
/// </summary>
/// <remarks>
/// <para>
/// Each call is one attempt: retries over time (the file not published yet, a failed download, a limit lifted at midnight) belong to
/// whoever schedules it (a hosted service, a cron job, a timer). A check never refreshes or restores a day by itself.
/// </para>
/// <para>
/// Minor versions may add methods to this interface (ADR-0029). If you implement it yourself, e.g. as a decorator, a new method breaks
/// your build until you add it; a <c>throw new NotImplementedException();</c> stub is enough for the methods your code doesn't call.
/// Calling and mocking the interface aren't affected.
/// </para>
/// </remarks>
[CallerOnlyInterface]
public interface IWhiteListFlatFileRefresher
{
    /// <summary>
    /// Refreshes today's day (the Europe/Warsaw date), as <see cref="RefreshAsync(DateTime, CancellationToken)"/> does.
    /// </summary>
    /// <param name="cancellationToken">Cancels the refresh; the stores keep what they had.</param>
    /// <returns>What the refresh of today's day did, or the first error (see
    /// <see cref="RefreshAsync(DateTime, CancellationToken)"/>).</returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="InvalidOperationException">The retention policy returned <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings a day into the hot store (nothing to do when it has the day; from the cold cache when it has the day's archive; otherwise
    /// downloaded, saved to the archive stores and imported), then applies the retention policy and the archive stores' limits. A
    /// stored archive that fails its check is downloaded again or replaced by the day's previous archive, as
    /// <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else by the day's original in the ministry archive store.
    /// </summary>
    /// <param name="date">The day; only the date part is used. A download accepts at most tomorrow (Europe/Warsaw); the ministry keeps
    /// the last 30 days.</param>
    /// <param name="cancellationToken">Cancels the refresh; the stores keep what they had.</param>
    /// <returns>What the refresh did (<see cref="WhiteListFlatFileRefreshResult"/>), or the first error: the stores', the archive
    /// format's or the download client's (e.g. a <see cref="WhiteListFlatFileNotPublishedError"/> before the day is published, an
    /// <see cref="IntegrityCheckFailedError"/> of a damaged file); <see cref="WhiteListFlatFileRefresher.RefreshAsync(DateTime, CancellationToken)"/>
    /// lists them.</returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="InvalidOperationException">The retention policy returned <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings a day back from the cold cache into the hot store (nothing to do when the hot store has the day), then applies the
    /// retention policy. To check a past day, restore it, then call the verifier with that date. An archive that fails its check is
    /// downloaded again or replaced by the day's previous archive, as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else
    /// by the day's original in the ministry archive store.
    /// </summary>
    /// <param name="date">The day; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the restore; the stores keep what they had.</param>
    /// <returns>What the restore did (<see cref="WhiteListFlatFileRefreshResult"/>); a <see cref="NotFoundError"/> when the cold cache
    /// doesn't have the day; or the first other error, which
    /// <see cref="WhiteListFlatFileRefresher.RestoreAsync(DateTime, CancellationToken)"/> lists.</returns>
    /// <exception cref="InvalidOperationException">The refresher has no cold cache to restore from, or the retention policy returned
    /// <see langword="null"/>.</exception>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces a day of the hot store, e.g. one a <see cref="IWhiteListFlatFileDamageSource"/> reported as damaged, with a whole one:
    /// from the cold cache when it has the day's archive (a damaged archive is handled as
    /// <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else by the day's original in the ministry archive store), otherwise
    /// downloaded and saved to the archive stores. It applies no retention policy and no limits.
    /// </summary>
    /// <param name="date">The day; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the repair; the hot store keeps the day it had, unless the store can't replace a day in one
    /// swap (<see cref="IWhiteListFlatFileReplaceableStore"/>) and the repair had already deleted it.</param>
    /// <returns>What the repair did (<see cref="WhiteListFlatFileRefreshResult"/>); a <see cref="NotFoundError"/> when the hot store doesn't
    /// have the day; or the first other error, which <see cref="WhiteListFlatFileRefresher.RepairAsync(DateTime, CancellationToken)"/>
    /// lists. The hot store then keeps the day as it was, unless the repair lost it: then the day is missing until a refresh or a
    /// restore brings it back (that method's remarks say when).</returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(DateTime date, CancellationToken cancellationToken = default);
}
