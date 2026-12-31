using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

// What the refresher writes to the stores: saving a download to the archive stores, and applying the limits after a refresh or a
// restore. A file of its own so that its mutants get a mutation shard of their own (#604, ADR-0028's split by file); the restore and
// the import are in WhiteListFlatFileRefresher.Restore.cs, the class's description in WhiteListFlatFileRefresher.cs.
public sealed partial class WhiteListFlatFileRefresher
{
    // Downloads the day, saves the ministry's original and the encoded archive, and imports the day.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> DownloadAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var date = day.ToPublicDate();
        using var kept = new KeptArchive();
        var downloaded = await _downloadClient.DownloadAsync(date, kept, cancellationToken).ConfigureAwait(false);
        if (downloaded.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(downloaded.Errors);

        using var downloadedDay = downloaded.Value;
        return await SaveAndImportAsync(downloadedDay, kept.Archive!, _coldCache, damage: null, cancellationToken).ConfigureAwait(false);
    }

    // Saves the downloaded day to the archive stores (replacing the archive in `archiveStore` that failed its check with `damage`, when
    // there is one), then imports it.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> SaveAndImportAsync(WhiteListFlatFileDay day, Stream archive,
        IWhiteListFlatFileArchiveStore? archiveStore, OpenUrzednikError? damage, CancellationToken cancellationToken)
    {
        var saved = await SaveAsync(day, archive, archiveStore, replace: damage is not null, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(saved.Errors);

        if (damage is not null)
        {
            // Logged once the checked download replaced the damaged archive, inside the call's span (ADR-0015).
            _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null,
                "MF White List flat file archive of {date} in the archive store is damaged: {code}; the day came from {source}",
                "date", DateOnly.FromDateTime(day.Date).ToIso8601String(), "code", damage.Code, "source", "download");
        }

        return await ImportAsync(day, cancellationToken).ConfigureAwait(false);
    }

    // The ministry's original first: a failure there leaves the cold cache and the hot store as they were, so the next refresh
    // downloads the day again and saves the original then (the cold cache would otherwise answer it). Then the archive store (none
    // when the cold cache is off) saves the encoded archive, or replaces the damaged one.
    private async Task<OpenUrzednikResult> SaveAsync(WhiteListFlatFileDay day, Stream archive, IWhiteListFlatFileArchiveStore? archiveStore,
        bool replace, CancellationToken cancellationToken)
    {
        var ministryArchiveStore = _ministryArchiveStore;
        if (ministryArchiveStore is not null)
        {
            // What WhiteListFlatFileMinistryArchiveFormat encodes: the archive itself, unchanged.
            var savedOriginal = await ministryArchiveStore.SaveAsync(day.Date, archive, cancellationToken).ConfigureAwait(false);
            if (savedOriginal.IsFailure)
                return savedOriginal;

            archive.Position = 0;
        }

        if (archiveStore is null)
            return OpenUrzednikResult.Success();

        return await SaveEncodedAsync(day, archive, archiveStore, replace, cancellationToken).ConfigureAwait(false);
    }

    // Encodes the day with the archive format from the ministry's verified archive (a download's, or the ministry archive store's
    // original, #628) and saves it to the archive store, or replaces the damaged archive there.
    private async Task<OpenUrzednikResult> SaveEncodedAsync(WhiteListFlatFileDay day, Stream archive, IWhiteListFlatFileArchiveStore archiveStore,
        bool replace, CancellationToken cancellationToken)
    {
        var encoded = await _archiveFormat.EncodeAsync(day, archive, cancellationToken).ConfigureAwait(false);
        if (encoded.IsFailure)
            return OpenUrzednikResult.Failure(encoded.Errors);

        // The format may return the archive itself, which its KeptArchive disposes again: a second Dispose does nothing.
        using var bytes = encoded.Value;
        return replace
            ? await archiveStore.ReplaceAsync(day.Date, bytes, cancellationToken).ConfigureAwait(false)
            : await archiveStore.SaveAsync(day.Date, bytes, cancellationToken).ConfigureAwait(false);
    }

    // After a refresh: the retention policy, then each archive store's limit. Returns the hot days the policy deleted.
    private async Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ApplyLimitsAsync(DateOnly day, DateTime? added, CancellationToken cancellationToken)
    {
        var trimmed = await TrimHotStoreAsync(added, WhiteListFlatFileRetentionReason.Refresh, cancellationToken).ConfigureAwait(false);
        if (trimmed.IsFailure)
            return trimmed;

        var coldCache = _coldCache;
        if (coldCache is not null)
        {
            var trimmedCold = await TrimArchivesAsync(coldCache, _maxArchiveDays, day, cancellationToken).ConfigureAwait(false);
            if (trimmedCold.IsFailure)
                return OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(trimmedCold.Errors);
        }

        var ministryArchiveStore = _ministryArchiveStore;
        if (ministryArchiveStore is not null)
        {
            var trimmedOriginals = await TrimArchivesAsync(ministryArchiveStore, _maxMinistryArchiveDays, day, cancellationToken).ConfigureAwait(false);
            if (trimmedOriginals.IsFailure)
                return OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(trimmedOriginals.Errors);
        }

        return trimmed;
    }

    // Deletes, once each, the days the policy selects that the hot store lists, never the added day, and returns them in the policy's
    // order. A day another process deleted meanwhile (a NotFoundError) counts as deleted.
    private async Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> TrimHotStoreAsync(DateTime? added, WhiteListFlatFileRetentionReason reason,
        CancellationToken cancellationToken)
    {
        var listed = await _store.ListDaysAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
            return OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(listed.Errors);

        var storedDays = listed.Value;
        var selected = _retentionPolicy.SelectDaysToDelete(new WhiteListFlatFileRetentionContext(storedDays, added, reason))
            ?? throw new InvalidOperationException("The flat file's retention policy returned null; return an empty list to keep every day.");

        // Each stored date once: a selected day is deleted only while it is still in the set.
        var deletable = new HashSet<DateTime>();
        foreach (var stored in storedDays)
            deletable.Add(DateOnly.FromDateTime(stored).ToPublicDate());
        if (added.HasValue)
            deletable.Remove(added.Value);

        List<DateTime>? deletedDays = null;
        foreach (var selectedDay in selected)
        {
            var day = DateOnly.FromDateTime(selectedDay).ToPublicDate();
            if (!deletable.Remove(day))
                continue;

            var deleted = await _store.DeleteDayAsync(day, cancellationToken).ConfigureAwait(false);
            if (deleted.IsFailure && deleted.Errors[0] is not NotFoundError)
                return OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(deleted.Errors);

            (deletedDays ??= []).Add(day);
        }

        return OpenUrzednikResult.Success<IReadOnlyList<DateTime>>(deletedDays is null ? [] : deletedDays);
    }

    // Deletes the oldest days beyond maxDays, never the refreshed day's. An archive another process deleted meanwhile (a
    // NotFoundError) counts as deleted.
    private static async Task<OpenUrzednikResult> TrimArchivesAsync(IWhiteListFlatFileArchiveStore store, int maxDays, DateOnly refreshed,
        CancellationToken cancellationToken)
    {
        var listed = await store.ListDaysAsync(cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
            return OpenUrzednikResult.Failure(listed.Errors);

        // Oldest first, whatever order the store lists them in.
        var archives = new List<WhiteListFlatFileArchiveInfo>(listed.Value);
        archives.Sort(static (left, right) => left.Date.CompareTo(right.Date));
        var excess = archives.Count - maxDays;
        foreach (var archive in archives)
        {
            if (excess <= 0)
                break;
            if (DateOnly.FromDateTime(archive.Date).DayNumber == refreshed.DayNumber)
                continue;

            var deleted = await store.DeleteDayAsync(archive.Date, cancellationToken).ConfigureAwait(false);
            if (deleted.IsFailure && deleted.Errors[0] is not NotFoundError)
                return deleted;

            excess--;
        }

        return OpenUrzednikResult.Success();
    }
}
