using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

// How the refresher brings a day in from a store: restoring a stored archive (or what replaces it when it is damaged) and importing
// the day into the hot store. A file of its own so that its mutants get a mutation shard of their own (#604, ADR-0028's split by
// file); the class's description is in WhiteListFlatFileRefresher.cs.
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
}
