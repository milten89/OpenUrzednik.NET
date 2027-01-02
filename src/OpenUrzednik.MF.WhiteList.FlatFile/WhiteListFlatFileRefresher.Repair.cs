using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

// The repair of a damaged day of the hot store (#554): a whole day from the archive stores or the ministry, as a refresh or a restore gets
// one (WhiteListFlatFileRefresher.cs, WhiteListFlatFileRefresher.Restore.cs), and its swap in the hot store. A file of its own so that its
// mutants get a mutation shard of their own (ADR-0028's split by file); the class's description is in WhiteListFlatFileRefresher.cs.
public sealed partial class WhiteListFlatFileRefresher
{
    /// <summary>
    /// Replaces a day of the hot store with a whole one, e.g. a day that <see cref="WhiteListFlatFileDiskStore.DayDamaged"/> reported as
    /// damaged: from the archive store when it has the day's archive (also when <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> is 0,
    /// as a restore does), otherwise downloaded and saved to the archive stores as a refresh saves it. An archive that fails its check is
    /// downloaded again or replaced by the day's previous archive, as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else
    /// by the day's original in the ministry archive store. It replaces the stored day whether or not it is damaged, and applies neither
    /// the retention policy nor the archive stores' limits.
    /// </summary>
    /// <remarks>
    /// The hot store answers from the day it has until the new one is ready: lookups that read the damaged parts keep failing, and the
    /// others answer. Then a store that implements <see cref="IWhiteListFlatFileReplaceableStore"/>, as both built-in ones do, replaces the
    /// day in one swap. From another store the repair deletes the day and imports the new one, so the day is missing in between, and it
    /// stays missing when that import fails or is cancelled. The disk store too can lose the day, when its swap takes two renames and fails
    /// between them (<see cref="WhiteListFlatFileDiskStore.ReplaceAsync"/>). A later repair of a missing day returns the store's
    /// <see cref="NotFoundError"/>, and a refresh or a restore brings the day back.
    /// </remarks>
    /// <param name="date">The day; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the repair; the hot store keeps the day it had (but see the remarks for a store that can't
    /// replace a day).</param>
    /// <returns>
    /// What the repair did (<see cref="WhiteListFlatFileRefreshResult"/>: the day's info in the hot store, where the new day came from and
    /// whether a damaged archive was replaced; no deleted days and no damaged blocks); the hot store's <see cref="NotFoundError"/> when it
    /// doesn't have the day (a disk store whose <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> isn't
    /// <see cref="WhiteListFlatFileDamagedDay.Keep"/> takes a damaged day out: refresh or restore it instead), or another error of the
    /// store that isn't an <see cref="IntegrityCheckFailedError"/>; or the first error of getting the day, as
    /// <see cref="RefreshAsync(DateTime, CancellationToken)"/> returns it (e.g. a <see cref="WhiteListFlatFileExpiredError"/> for a day
    /// without an archive that the ministry no longer keeps, or the damaged archive's error when nothing replaced it). A day with damaged
    /// blocks (#553) never replaces the stored one.
    /// </returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(DateTime date, CancellationToken cancellationToken = default)
        => RepairCoreAsync(DateOnly.FromDateTime(date), cancellationToken);

    private async Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairCoreAsync(DateOnly day, CancellationToken cancellationToken)
    {
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.repair");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        // A day the store can't open because it is damaged returns its check's error, which is what the repair is for; a day with a
        // damaged block opens. A day the store doesn't have isn't brought in, and a store that fails otherwise can't take a new day.
        var stored = await _store.GetDayAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure && stored.Errors[0] is not IntegrityCheckFailedError)
            return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(stored.Errors, span));

        var fetched = await FetchAsync(day, _archiveStore, new Call(span, IsRepair: true), cancellationToken).ConfigureAwait(false);
        return operation.Complete(fetched.IsFailure
            ? Failed<WhiteListFlatFileRefreshResult>(fetched.Errors, span)
            : OpenUrzednikResult.Success(fetched.Value.ToResult([])));
    }

    // Replaces the hot store's day: in one swap when the store can, else by a delete and an import. A day that is gone by now isn't
    // brought back either way: the store returns its NotFoundError.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> ReplaceAsync(WhiteListFlatFileDay day, IOpenUrzednikSpan repair,
        CancellationToken cancellationToken)
    {
        var replaceableStore = _store as IWhiteListFlatFileReplaceableStore;
        if (replaceableStore is null)
        {
            repair.SetTag("mf_white_list_flat_file.swap", "delete_import");
            var deleted = await _store.DeleteDayAsync(day.Date, cancellationToken).ConfigureAwait(false);
            return deleted.IsFailure
                ? OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(deleted.Errors)
                : await ImportAsync(day, cancellationToken).ConfigureAwait(false);
        }

        repair.SetTag("mf_white_list_flat_file.swap", "replace");
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.replace");
        TagDay(operation.Span, day);
        var replaced = await replaceableStore.ReplaceAsync(day, cancellationToken).ConfigureAwait(false);
        return operation.Complete(Stored(day, replaced, operation.Span));
    }
}
