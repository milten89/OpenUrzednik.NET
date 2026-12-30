using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

// What the refresher does with the stores once it knows where the day comes from: restoring a stored archive (or what replaces it when
// it is damaged), saving a download to the archive stores, importing a day into the hot store and applying the limits. A file of its
// own so that its mutants get a mutation shard of their own (#604, ADR-0028's split by file); the class's description is in
// WhiteListFlatFileRefresher.cs.
public sealed partial class WhiteListFlatFileRefresher
{
    // Restores the day from the archive the store opened, or as DamagedArchive says when the archive fails its check. The caller
    // disposes the stored stream after this returns, so after the decoded content, which may read from it until then
    // (IWhiteListFlatFileArchiveFormat); a replace renames the stored file meanwhile, which the built-in store's sharing allows.
    private async Task<OpenUrzednikResult<Fetched>> RestoreFromAsync(DateOnly day, IWhiteListFlatFileArchiveStore store, Stream stored,
        IOpenUrzednikSpan span, CancellationToken cancellationToken)
    {
        span.SetTag("mf_white_list_flat_file.source", "archive");
        var restored = await OpenStoredAsync(day, stored, cancellationToken).ConfigureAwait(false);
        if (restored.IsSuccess)
        {
            using var restoredDay = restored.Value;
            return Fetched.From(await ImportAsync(restoredDay, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.Archive);
        }

        if (!IsDamage(restored.Errors))
            return OpenUrzednikResult.Failure<Fetched>(restored.Errors);

        IReadOnlyList<OpenUrzednikError> errors = restored.Errors;
        if (_damagedArchive == WhiteListFlatFileDamagedArchive.Redownload)
        {
            // The checked download replaces the damaged archive, which the store keeps as the day's previous one.
            span.SetTag("mf_white_list_flat_file.source", "download");
            var date = day.ToPublicDate();
            using var kept = new KeptArchive();
            var downloaded = await _downloadClient.DownloadAsync(date, kept, cancellationToken).ConfigureAwait(false);
            if (downloaded.IsSuccess)
            {
                using var downloadedDay = downloaded.Value;
                var imported = await SaveAndImportAsync(downloadedDay, kept.Archive!, store, damage: errors[0], cancellationToken).ConfigureAwait(false);
                return Fetched.From(imported, WhiteListFlatFileRefreshSource.Download, replacedDamagedArchive: true);
            }

            // The damage stays first: the download's errors of an expired or unpublished day are NotFoundErrors, which as the first
            // error would say that the archive store doesn't have the day.
            errors = [.. errors, .. downloaded.Errors];
        }

        return await RestorePreviousAsync(day, store, errors, span, cancellationToken).ConfigureAwait(false);
    }

    // The day's previous archive when it passes its check; otherwise the errors so far, followed by the previous archive's own errors
    // when it has one that failed.
    private async Task<OpenUrzednikResult<Fetched>> RestorePreviousAsync(DateOnly day, IWhiteListFlatFileArchiveStore store,
        IReadOnlyList<OpenUrzednikError> errors, IOpenUrzednikSpan span, CancellationToken cancellationToken)
    {
        span.SetTag("mf_white_list_flat_file.source", "previous_archive");
        var opened = await store.OpenPreviousAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Errors[0] is NotFoundError
                ? OpenUrzednikResult.Failure<Fetched>(errors)
                : OpenUrzednikResult.Failure<Fetched>([.. errors, .. opened.Errors]);
        }

        OpenUrzednikResult<WhiteListFlatFileDay> restored;
        using (var previous = opened.Value)
            restored = await OpenStoredAsync(day, previous, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
            return OpenUrzednikResult.Failure<Fetched>([.. errors, .. restored.Errors]);

        // The damage, which stays the first error, is logged once the previous archive passed its check, inside the call's span (ADR-0015).
        _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null,
            "MF White List flat file archive of {date} in the archive store is damaged: {code}; the day came from {source}",
            "date", day.ToIso8601String(), "code", errors[0].Code, "source", "previous_archive");
        using var restoredDay = restored.Value;
        return Fetched.From(await ImportAsync(restoredDay, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.PreviousArchive);
    }

    // Decodes a stored archive and opens it through the download client, which checks it and copies it to a work file.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenStoredAsync(DateOnly day, Stream stored, CancellationToken cancellationToken)
    {
        var date = day.ToPublicDate();
        var decoded = await _archiveFormat.DecodeAsync(date, stored, cancellationToken).ConfigureAwait(false);
        if (decoded.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDay>(decoded.Errors);

        using var content = decoded.Value;
        return content.Kind == WhiteListFlatFileArchiveKind.MinistryArchive
            ? await _downloadClient.OpenArchiveAsync(date, content.Stream, cancellationToken).ConfigureAwait(false)
            : await _downloadClient.OpenBinaryAsync(date, content.Stream, cancellationToken).ConfigureAwait(false);
    }

    // A stored archive that fails its check: the format doesn't recognize it, or the client's check of it fails.
    private static bool IsDamage(IReadOnlyList<OpenUrzednikError> errors) => errors[0] is IntegrityCheckFailedError or SerializationError;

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

        var encoded = await _archiveFormat.EncodeAsync(day, archive, cancellationToken).ConfigureAwait(false);
        if (encoded.IsFailure)
            return OpenUrzednikResult.Failure(encoded.Errors);

        // The format may return the archive itself, which the download's KeptArchive disposes again: a second Dispose does nothing.
        using var bytes = encoded.Value;
        return replace
            ? await archiveStore.ReplaceAsync(day.Date, bytes, cancellationToken).ConfigureAwait(false)
            : await archiveStore.SaveAsync(day.Date, bytes, cancellationToken).ConfigureAwait(false);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.import");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day.Date, static d => DateOnly.FromDateTime(d).ToIso8601String());
        span.SetTag("mf_white_list_flat_file.active_count", day.ActiveCount);
        span.SetTag("mf_white_list_flat_file.exempt_count", day.ExemptCount);

        var imported = await _store.ImportAsync(day, cancellationToken).ConfigureAwait(false);
        if (imported.IsFailure)
            return operation.Complete(Failed<WhiteListFlatFileDayInfo>(imported.Errors, span));

        return operation.Complete(OpenUrzednikResult.Success(day.Info));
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
