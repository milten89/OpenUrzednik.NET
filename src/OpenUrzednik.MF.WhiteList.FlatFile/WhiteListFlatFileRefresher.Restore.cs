using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

// How the refresher brings a day in from a store: restoring a stored archive (or what replaces it when it is damaged: a download, the
// previous archive, the ministry archive store's original (#628), down to #553's last resort of a day with damaged blocks) and
// importing the day into the hot store (a repair replaces it there instead, WhiteListFlatFileRefresher.Repair.cs). A file of its own so
// that its mutants get a mutation shard of their own (#604, ADR-0028's split by file); the class's description is in
// WhiteListFlatFileRefresher.cs.
public sealed partial class WhiteListFlatFileRefresher
{
    // The refusal ImportDamagedAsync returns for a disk store that doesn't take a day with damaged blocks.
    private const string DamagedDayNotTriedMessage =
        "A block of the day's archive doesn't match its checksum, and the hot store doesn't take a day with damaged blocks (its DamagedDay isn't Keep), so the refresher didn't try to import the day in part.";

    // Restores the day from the archive the store opened, or as DamagedArchive says when the archive fails its check. The caller
    // disposes the stored stream after this returns, so after the decoded content, which may read from it until then
    // (IWhiteListFlatFileArchiveFormat); a replace renames the stored file meanwhile, which the built-in store's sharing allows.
    private async Task<OpenUrzednikResult<Fetched>> RestoreFromAsync(DateOnly day, IWhiteListFlatFileArchiveStore store, Stream stored,
        Call call, CancellationToken cancellationToken)
    {
        call.Span.SetTag("mf_white_list_flat_file.source", "archive");
        var restored = await OpenStoredAsync(day, stored, cancellationToken).ConfigureAwait(false);
        if (restored.IsSuccess)
        {
            using var restoredDay = restored.Value;
            return Fetched.From(await StoreAsync(restoredDay, call, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.Archive);
        }

        if (!IsDamage(restored.Errors))
            return OpenUrzednikResult.Failure<Fetched>(restored.Errors);

        IReadOnlyList<OpenUrzednikError> errors = restored.Errors;
        if (_damagedArchive == WhiteListFlatFileDamagedArchive.Redownload)
        {
            // The checked download replaces the damaged archive, which the store keeps as the day's previous one.
            call.Span.SetTag("mf_white_list_flat_file.source", "download");
            var date = day.ToPublicDate();
            using var kept = new KeptArchive();
            var downloaded = await _downloadClient.DownloadAsync(date, kept, cancellationToken).ConfigureAwait(false);
            if (downloaded.IsSuccess)
            {
                using var downloadedDay = downloaded.Value;
                var imported = await SaveAndImportAsync(downloadedDay, kept.Archive!, store, damage: errors[0], call, cancellationToken).ConfigureAwait(false);
                return Fetched.From(imported, WhiteListFlatFileRefreshSource.Download, replacedDamagedArchive: true);
            }

            // The damage stays first: the download's errors of an expired or unpublished day are NotFoundErrors, which as the first
            // error would say that the archive store doesn't have the day.
            errors = [.. errors, .. downloaded.Errors];
        }

        return await RestorePreviousAsync(day, store, errors, call, cancellationToken).ConfigureAwait(false);
    }

    // The day's previous archive when it passes its check; otherwise the errors so far, followed by the previous archive's own errors
    // when it has one that failed.
    private async Task<OpenUrzednikResult<Fetched>> RestorePreviousAsync(DateOnly day, IWhiteListFlatFileArchiveStore store,
        IReadOnlyList<OpenUrzednikError> errors, Call call, CancellationToken cancellationToken)
    {
        call.Span.SetTag("mf_white_list_flat_file.source", "previous_archive");
        var opened = await store.OpenPreviousAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return await RestoreOriginalAsync(day, store, WithOpenFailure(errors, opened.Errors), previousDamage: null, call, cancellationToken)
                .ConfigureAwait(false);
        }

        OpenUrzednikResult<WhiteListFlatFileDay> restored;
        using (var previous = opened.Value)
            restored = await OpenStoredAsync(day, previous, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
        {
            var previousDamage = restored.Errors[0] as WhiteListFlatFileBlockDamagedError;
            return await RestoreOriginalAsync(day, store, [.. errors, .. restored.Errors], previousDamage, call, cancellationToken).ConfigureAwait(false);
        }

        LogRestoredFromPrevious(day, errors[0]);
        using var restoredDay = restored.Value;
        return Fetched.From(await StoreAsync(restoredDay, call, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.PreviousArchive);
    }

    // The day's original .7z in the ministry archive store, once neither a download nor the previous archive restored the day (#628,
    // maintainer's decisions of 31.12.2026): any day, checked in full. With Redownload the original's encoding replaces the damaged
    // archive, which the store keeps as the previous one (the failed previous goes), as a download's does; with KeepPrevious no archive
    // store changes. No ministry archive store, or no original of the day in it, skips it; another failure of the store or the original's
    // check adds its errors after the errors so far (the archive's damage stays first), and #553's last resort follows as without the
    // step. A failed replace returns the store's error.
    private async Task<OpenUrzednikResult<Fetched>> RestoreOriginalAsync(DateOnly day, IWhiteListFlatFileArchiveStore store,
        IReadOnlyList<OpenUrzednikError> errors, WhiteListFlatFileBlockDamagedError? previousDamage, Call call,
        CancellationToken cancellationToken)
    {
        var ministryArchiveStore = _ministryArchiveStore;
        if (ministryArchiveStore is null)
            return await ImportDamagedAsync(day, store, errors, previousDamage, call, cancellationToken).ConfigureAwait(false);

        var date = day.ToPublicDate();
        var opened = await ministryArchiveStore.OpenAsync(date, cancellationToken).ConfigureAwait(false);
        // A store without the day skips the step, so the tag keeps the source tried before it; any other failure is this source's.
        if (opened.IsSuccess || !IsMissing(opened.Errors))
            call.Span.SetTag("mf_white_list_flat_file.source", "ministry_archive");
        if (opened.IsFailure)
            return await ImportDamagedAsync(day, store, WithOpenFailure(errors, opened.Errors), previousDamage, call, cancellationToken).ConfigureAwait(false);

        // Only a replace encodes from the original's copy in the work directory; otherwise the client deletes the copy once it is
        // decoded, so it doesn't stay through the import.
        var replace = _damagedArchive == WhiteListFlatFileDamagedArchive.Redownload;
        using var kept = replace ? new KeptArchive() : null;
        OpenUrzednikResult<WhiteListFlatFileDay> restored;
        using (var original = opened.Value)
            restored = await _downloadClient.OpenArchiveAsync(date, original, kept, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
        {
            return await ImportDamagedAsync(day, store, [.. errors, .. restored.Errors], previousDamage, call, cancellationToken)
                .ConfigureAwait(false);
        }

        using var restoredDay = restored.Value;
        if (replace)
        {
            var replaced = await SaveEncodedAsync(restoredDay, kept!.Archive!, store, replace: true, cancellationToken).ConfigureAwait(false);
            if (replaced.IsFailure)
                return OpenUrzednikResult.Failure<Fetched>(replaced.Errors);
        }

        LogArchiveDamaged(day, errors[0], "ministry_archive");
        return Fetched.From(await StoreAsync(restoredDay, call, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.MinistryArchive,
            replacedDamagedArchive: replace);
    }

    // The last resort after DamagedArchive's handling failed (#553, maintainer's decisions of 30.12.2026): a day the ministry no longer
    // keeps whose archive fails only on damaged blocks of its lists and indexes is imported with them into a built-in hot store, which
    // fails the lookups that would read them. The current archive first, else the previous one when its own check failed on a damaged
    // block (`previousDamage`); anything else, or a day the ministry still keeps, returns the errors so far. A disk store that doesn't
    // take a day with damaged blocks gets no attempt: any block error of either archive returns a refusal followed by the errors so far,
    // without the second decode and copy, so a damaged masks block and a failure that a second read wouldn't find are refused too (the
    // next attempt's strict read still recovers from the latter); the store's own refusal stays as the safety net. A repair (#554) never
    // comes to it: only a whole day replaces the stored one, which may have fewer damaged blocks than the archive.
    private async Task<OpenUrzednikResult<Fetched>> ImportDamagedAsync(DateOnly day, IWhiteListFlatFileArchiveStore store,
        IReadOnlyList<OpenUrzednikError> errors, WhiteListFlatFileBlockDamagedError? previousDamage, Call call,
        CancellationToken cancellationToken)
    {
        if (call.IsRepair)
            return OpenUrzednikResult.Failure<Fetched>(errors);

        var expired = day.DayNumber < WarsawCalendar.Today(_timeProvider).DayNumber - WhiteListFlatFileErrorMapping.RetentionDays;
        var damage = errors[0] as WhiteListFlatFileBlockDamagedError ?? previousDamage;
        if (!expired || damage is null || _store is not (WhiteListFlatFileMemoryStore or WhiteListFlatFileDiskStore))
            return OpenUrzednikResult.Failure<Fetched>(errors);
        if (_store is WhiteListFlatFileDiskStore { RefusesDamagedDays: true })
            return OpenUrzednikResult.Failure<Fetched>([new WhiteListFlatFileBlockDamagedError(DamagedDayNotTriedMessage, damage.Offset), .. errors]);

        var date = day.ToPublicDate();
        if (errors[0] is WhiteListFlatFileBlockDamagedError)
        {
            var current = await store.OpenAsync(date, cancellationToken).ConfigureAwait(false);
            var imported = await ImportDamagedFromAsync(day, current, WhiteListFlatFileRefreshSource.Archive, errors[0], call, cancellationToken)
                .ConfigureAwait(false);
            if (imported.HasValue)
                return imported.GetValueOrDefault();
        }

        if (previousDamage is not null)
        {
            var previous = await store.OpenPreviousAsync(date, cancellationToken).ConfigureAwait(false);
            var imported = await ImportDamagedFromAsync(day, previous, WhiteListFlatFileRefreshSource.PreviousArchive, errors[0], call, cancellationToken)
                .ConfigureAwait(false);
            if (imported.HasValue)
                return imported.GetValueOrDefault();
        }

        return OpenUrzednikResult.Failure<Fetched>(errors);
    }

    // Opens a stored archive again with its damaged blocks and imports the day: the import's outcome, or null when the store can't open
    // the archive, the format doesn't decode it, it holds the ministry's .7z (which can't be imported in part) or its binary day file is
    // damaged beyond the blocks of its lists and indexes. When this read finds no damaged block (the first read's failure didn't come
    // back), the open checked the day as the strict open does, and the day is imported as a restore: no tag, no damaged blocks, and from
    // the previous archive the log of the archive's damage (`damage`, the first error) that RestorePreviousAsync writes.
    private async Task<OpenUrzednikResult<Fetched>?> ImportDamagedFromAsync(DateOnly day, OpenUrzednikResult<Stream> opened,
        WhiteListFlatFileRefreshSource source, OpenUrzednikError damage, Call call, CancellationToken cancellationToken)
    {
        if (opened.IsFailure)
            return null;

        using var stored = opened.Value;
        var date = day.ToPublicDate();
        var decoded = await _archiveFormat.DecodeAsync(date, stored, cancellationToken).ConfigureAwait(false);
        if (decoded.IsFailure)
            return null;

        using var content = decoded.Value;
        if (content.Kind != WhiteListFlatFileArchiveKind.Binary)
            return null;

        var damaged = await _downloadClient.OpenDamagedBinaryAsync(date, content.Stream, cancellationToken).ConfigureAwait(false);
        if (damaged.IsFailure)
            return null;

        using var damagedDay = damaged.Value;
        var sourceName = source == WhiteListFlatFileRefreshSource.Archive ? "archive" : "previous_archive";
        call.Span.SetTag("mf_white_list_flat_file.source", sourceName);
        var imported = await ImportAsync(damagedDay, cancellationToken).ConfigureAwait(false);
        var damagedBlockCount = damagedDay.DamagedBlocks.LongLength;
        if (imported.IsSuccess && damagedBlockCount != 0)
        {
            // Logged once the day is in the hot store, inside the call's span (ADR-0015).
            call.Span.SetTag("mf_white_list_flat_file.damaged_blocks", damagedBlockCount);
            _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DamagedDayImported, null,
                "MF White List flat file of {date} imported from {source} with {damagedBlocks} damaged blocks; the lookups that read them fail",
                "date", day.ToIso8601String(), "source", sourceName, "damagedBlocks", damagedBlockCount);
        }
        else if (imported.IsSuccess && source == WhiteListFlatFileRefreshSource.PreviousArchive)
        {
            LogRestoredFromPrevious(day, damage);
        }

        return Fetched.From(imported, source, damagedBlockCount: damagedBlockCount);
    }

    // The archive's damage (the first error) once the day came from the previous archive, which passed its check: logged inside the
    // call's span (ADR-0015).
    private void LogRestoredFromPrevious(DateOnly day, OpenUrzednikError damage) => LogArchiveDamaged(day, damage, "previous_archive");

    // The archive's damage (the first error) once the day came from `source` instead.
    private void LogArchiveDamaged(DateOnly day, OpenUrzednikError damage, string source)
        => _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null,
            "MF White List flat file archive of {date} in the archive store is damaged: {code}; the day came from {source}",
            "date", day.ToIso8601String(), "code", damage.Code, "source", source);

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

    // The errors so far, followed by a store's errors of an archive it failed to open, unless it doesn't have the archive (a NotFoundError).
    private static IReadOnlyList<OpenUrzednikError> WithOpenFailure(IReadOnlyList<OpenUrzednikError> errors, IReadOnlyList<OpenUrzednikError> openErrors)
        => IsMissing(openErrors) ? errors : [.. errors, .. openErrors];

    // The store doesn't have the archive it was asked for, as opposed to failing to open it.
    private static bool IsMissing(IReadOnlyList<OpenUrzednikError> openErrors) => openErrors[0] is NotFoundError;

    // A stored archive that fails its check: the format doesn't recognize it, or the client's check of it fails.
    private static bool IsDamage(IReadOnlyList<OpenUrzednikError> errors) => errors[0] is IntegrityCheckFailedError or SerializationError;

    // Brings a whole day into the hot store as the call does: a refresh or a restore imports it, a repair replaces the stored one.
    private Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> StoreAsync(WhiteListFlatFileDay day, Call call, CancellationToken cancellationToken)
        => call.IsRepair ? ReplaceAsync(day, call.Span, cancellationToken) : ImportAsync(day, cancellationToken);

    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.import");
        TagDay(operation.Span, day);
        var imported = await _store.ImportAsync(day, cancellationToken).ConfigureAwait(false);
        return operation.Complete(Stored(day, imported, operation.Span));
    }

    // The day an import's or a replace's span is about.
    private static void TagDay(IOpenUrzednikSpan span, WhiteListFlatFileDay day)
    {
        span.SetTagIfRecording("mf_white_list_flat_file.date", day.Date, static d => DateOnly.FromDateTime(d).ToIso8601String());
        span.SetTag("mf_white_list_flat_file.active_count", day.ActiveCount);
        span.SetTag("mf_white_list_flat_file.exempt_count", day.ExemptCount);
    }

    // The day's info once the hot store took the day, or the store's errors, recorded on the span.
    private static OpenUrzednikResult<WhiteListFlatFileDayInfo> Stored(WhiteListFlatFileDay day, OpenUrzednikResult stored, IOpenUrzednikSpan span)
        => stored.IsSuccess ? OpenUrzednikResult.Success(day.Info) : Failed<WhiteListFlatFileDayInfo>(stored.Errors, span);
}
