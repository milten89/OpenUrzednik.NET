using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Keeps the hot store and the cold cache up to date (ADR-0027): <see cref="RefreshAsync(DateTime, CancellationToken)"/> brings a day
/// into the hot store (from the cold cache when it has the day, otherwise from the ministry) and applies the limits;
/// <see cref="RestoreAsync"/> brings a past day back from the cold cache, e.g. for an audit. Each call is one attempt: retries over time
/// (the file not published yet, a failed download, a limit lifted at midnight) belong to whoever schedules it (a hosted service, a cron
/// job, a timer).
/// </summary>
/// <remarks>
/// <para>
/// A refresh does nothing to import when the hot store has the day. Otherwise it restores the day from the archive store when it has
/// the day's archive, or downloads it: saves the ministry's <c>.7z</c> to the ministry archive store when there is one, encodes the day
/// with the archive format and saves it to the archive store (unless <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> is 0),
/// and imports it into the hot store. Then it applies the retention policy to the hot store, and
/// <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> and <see cref="WhiteListFlatFileOptions.MaxMinistryArchiveDays"/> to the
/// archive stores (oldest first, never the refreshed day).
/// </para>
/// <para>
/// A stored archive that fails its check (the archive format doesn't recognize it, or the download client's check fails) is handled
/// as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, in a refresh and in a restore. By default
/// (<see cref="WhiteListFlatFileDamagedArchive.Redownload"/>) the day is downloaded again: its checked download replaces the damaged
/// archive, which the archive store keeps as the day's previous archive, and the day is imported from it. If the download fails, the
/// stored archive stays and the day's previous archive is restored when it passes its check; otherwise the call returns the
/// damaged archive's error followed by the download's errors. With <see cref="WhiteListFlatFileDamagedArchive.KeepPrevious"/>, only the
/// previous archive is tried. No archive is deleted before a checked replacement is in place. A replaced archive and a restore from
/// the previous archive are logged as <see cref="WhiteListFlatFileLogEvents.ArchiveDamaged"/>. The result's
/// <see cref="WhiteListFlatFileRefreshResult.Source"/> and the span's <c>mf_white_list_flat_file.source</c> tag tell where the day came
/// from: the hot store (<c>hot_store</c>), its archive (<c>archive</c>), a download (<c>download</c>) or its previous archive
/// (<c>previous_archive</c>).
/// </para>
/// <para>
/// A day more than 30 days back in Warsaw, which the ministry no longer keeps, has a last resort (#553): when its archive and the
/// previous archive fail their checks and nothing replaced them, and the archive (else the previous one) is the library's binary day
/// file with damage only in 4 KiB blocks of its lists and prefix indexes, the day is imported with those blocks into a
/// <see cref="WhiteListFlatFileMemoryStore"/> or a <see cref="WhiteListFlatFileDiskStore"/>, whose lookups that would read them return
/// <see cref="WhiteListFlatFileBlockDamagedError"/>. A disk store whose <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> isn't
/// <see cref="WhiteListFlatFileDamagedDay.Keep"/> refuses such a day with that error. The result's
/// <see cref="WhiteListFlatFileRefreshResult.DamagedBlockCount"/> and the span's <c>mf_white_list_flat_file.damaged_blocks</c> tag count
/// the blocks, and <see cref="WhiteListFlatFileLogEvents.DamagedDayImported"/> is logged. A ministry's <c>.7z</c>, a damaged header, block
/// table or masks, a day the ministry still keeps and another hot store keep the errors above.
/// </para>
/// <para>
/// A failure (a returned error or an exception) keeps everything the stores had: a save that succeeded before it stays, and the next
/// refresh goes on from there. A failed save to the ministry archive store fails the refresh before the cold cache and the hot store
/// change, so the next refresh downloads the day again and saves the original then. A delete that fails after a successful import
/// doesn't undo the import: the refresh returns the store's error, and the next refresh tries again. Restores always read the archive
/// store, never the ministry archive store.
/// </para>
/// <para>
/// The refresher is thread-safe, but two refreshes of one day at once both download it; the stores keep one copy. Local file-system
/// failures of the download client's work directory and of the built-in stores propagate as <see cref="IOException"/> or
/// <see cref="UnauthorizedAccessException"/> (ADR-0027).
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileRefresher : IWhiteListFlatFileRefresher
{
    // How two disk archive stores' directories compare: Windows paths ignore case, Linux paths don't. macOS isn't covered: APFS ignores
    // case by default, so a case-only difference there passes as two directories.
    // Stryker disable once Conditional : false survivor, Stryker can't activate a static field initializer (sn#3897); a case-sensitive comparison on Windows fails Constructor_DiskArchiveStoresOfOneDirectoryInAnotherCase_ThrowOnlyOnWindows (checked by hand)
    private static readonly StringComparison DirectoryComparison =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly WhiteListFlatFileDownloadClient _downloadClient;
    private readonly IWhiteListFlatFileStore _store;
    private readonly IWhiteListFlatFileArchiveStore? _archiveStore;
    private readonly IWhiteListFlatFileArchiveStore? _coldCache;
    private readonly IWhiteListFlatFileArchiveStore? _ministryArchiveStore;
    private readonly IWhiteListFlatFileArchiveFormat _archiveFormat;
    private readonly IWhiteListFlatFileRetentionPolicy _retentionPolicy;
    private readonly int _maxArchiveDays;
    private readonly int _maxMinistryArchiveDays;
    private readonly WhiteListFlatFileDamagedArchive _damagedArchive;
    private readonly TimeProvider _timeProvider;
    private readonly WhiteListFlatFileOperations _operations;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileRefresher"/> class with the default settings: the binary archive
    /// format, the default retention policy (the 2 newest days), no ministry archive store and 30 days in the cold cache.
    /// </summary>
    /// <param name="downloadClient">The client that downloads and opens the days.</param>
    /// <param name="store">The hot store, e.g. a <see cref="WhiteListFlatFileDiskStore"/>.</param>
    /// <param name="archiveStore">The cold cache, e.g. a <see cref="WhiteListFlatFileDiskArchiveStore"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="downloadClient"/>, <paramref name="store"/> or
    /// <paramref name="archiveStore"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileRefresher(WhiteListFlatFileDownloadClient downloadClient, IWhiteListFlatFileStore store, IWhiteListFlatFileArchiveStore archiveStore)
        : this(downloadClient, store, archiveStore, archiveFormat: null, timeProvider: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileRefresher"/> class.
    /// </summary>
    /// <param name="downloadClient">The client that downloads and opens the days.</param>
    /// <param name="store">The hot store, e.g. a <see cref="WhiteListFlatFileDiskStore"/>.</param>
    /// <param name="archiveStore">The cold cache, e.g. a <see cref="WhiteListFlatFileDiskArchiveStore"/>; <see langword="null"/> only
    /// when <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> is 0 (then <see cref="RestoreAsync"/> can't be called). With
    /// <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> 0 a refresh neither reads nor writes it; a restore still reads it.</param>
    /// <param name="archiveFormat">What the cold cache keeps; <see langword="null"/> uses <see cref="WhiteListFlatFileBinaryArchiveFormat"/>.</param>
    /// <param name="retentionPolicy">Which hot days go after a refresh or a restore; <see langword="null"/> uses a
    /// <see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/> of <see cref="WhiteListFlatFileOptions.MaxStoreDays"/>.</param>
    /// <param name="ministryArchiveStore">A second archive store, for the ministry's original <c>.7z</c> of each downloaded day, kept
    /// unchanged (as <see cref="WhiteListFlatFileMinistryArchiveFormat"/> encodes it) up to
    /// <see cref="WhiteListFlatFileOptions.MaxMinistryArchiveDays"/>; <see langword="null"/> (the default) keeps none. It must be
    /// another store than <paramref name="archiveStore"/>, with a directory of its own: a default
    /// <see cref="WhiteListFlatFileDiskArchiveStore"/> uses the cold cache's default directory, so give it another one, e.g. an
    /// <c>originals</c> folder next to the cold cache's (<see cref="WhiteListFlatFileDiskArchiveStoreOptions.Directory"/>).</param>
    /// <param name="options">The caches' limits and <see cref="WhiteListFlatFileOptions.DamagedArchive"/>, validated here (<see cref="WhiteListFlatFileOptions.Validate"/>) and read once;
    /// <see langword="null"/> uses the defaults.</param>
    /// <param name="timeProvider">Clock for "today" (Europe/Warsaw date) of <see cref="RefreshAsync(CancellationToken)"/> and for the
    /// duration of untraced operations in the metrics; <see langword="null"/> uses <see cref="TimeProvider.System"/>.</param>
    /// <param name="telemetry">Logger, trace source and metrics of the refresher's operations; <see langword="null"/>, or a property left
    /// <see langword="null"/>, uses the default: no logging, and the <see cref="WhiteListFlatFileTelemetry.SourceName"/>
    /// <c>ActivitySource</c> and <c>Meter</c> on .NET 10 and later (none on the netstandard2.0 build) (ADR-0025). The refresher logs only
    /// <see cref="WhiteListFlatFileLogEvents.ArchiveDamaged"/> and <see cref="WhiteListFlatFileLogEvents.DamagedDayImported"/>. The
    /// download client keeps its own.</param>
    /// <exception cref="ArgumentNullException"><paramref name="downloadClient"/> or <paramref name="store"/> is <see langword="null"/>,
    /// or <paramref name="archiveStore"/> is <see langword="null"/> while the cold cache is on.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid (see <see cref="WhiteListFlatFileOptions.Validate"/>), or
    /// <paramref name="ministryArchiveStore"/> is <paramref name="archiveStore"/>, or both are <see cref="WhiteListFlatFileDiskArchiveStore"/>s
    /// of one directory.</exception>
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "ADR-0027 names these inputs of the refresher; each optional one is a service the DI package replaces on its own (#360), and WhiteListFlatFileOptions holds settings, not services, so a parameter object would be a second options type.")]
    public WhiteListFlatFileRefresher(WhiteListFlatFileDownloadClient downloadClient, IWhiteListFlatFileStore store, IWhiteListFlatFileArchiveStore? archiveStore,
        IWhiteListFlatFileArchiveFormat? archiveFormat = null, IWhiteListFlatFileRetentionPolicy? retentionPolicy = null,
        IWhiteListFlatFileArchiveStore? ministryArchiveStore = null, WhiteListFlatFileOptions? options = null, TimeProvider? timeProvider = null,
        OpenUrzednikTelemetry? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(downloadClient);
        ArgumentNullException.ThrowIfNull(store);
        options?.Validate();
        var settings = options ?? new WhiteListFlatFileOptions();
        if (archiveStore is null && settings.MaxArchiveDays > 0)
            throw new ArgumentNullException(nameof(archiveStore), "An archive store is needed unless WhiteListFlatFileOptions.MaxArchiveDays is 0.");
        if (ministryArchiveStore is not null && ReferenceEquals(ministryArchiveStore, archiveStore))
            throw new ArgumentException("The ministry archive store must be another store than the cold cache.", nameof(ministryArchiveStore));
        // Locals and `is not null`, not pattern variables in the condition: Stryker's `is not` mutant would leave them unassigned (CS0165),
        // which discards the condition's other mutants as compile-error collateral (ADR-0028).
        var ministryDiskStore = ministryArchiveStore as WhiteListFlatFileDiskArchiveStore;
        var diskStore = archiveStore as WhiteListFlatFileDiskArchiveStore;
        if (ministryDiskStore is not null && diskStore is not null && SameDirectory(ministryDiskStore.Directory, diskStore.Directory))
        {
            // The cold cache would keep the ministry's .7z of each day it saves second, and both limits would trim one directory.
            throw new ArgumentException(
                $"The ministry archive store needs a directory of its own; the cold cache uses {diskStore.Directory} too.", nameof(ministryArchiveStore));
        }

        _downloadClient = downloadClient;
        _store = store;
        _archiveStore = archiveStore;
        _coldCache = settings.MaxArchiveDays > 0 ? archiveStore : null;
        _ministryArchiveStore = ministryArchiveStore;
        _archiveFormat = archiveFormat ?? new WhiteListFlatFileBinaryArchiveFormat();
        _retentionPolicy = retentionPolicy ?? new WhiteListFlatFileNewestDaysRetentionPolicy(settings.MaxStoreDays);
        _maxArchiveDays = settings.MaxArchiveDays;
        _maxMinistryArchiveDays = settings.MaxMinistryArchiveDays;
        _damagedArchive = settings.DamagedArchive;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _operations = new WhiteListFlatFileOperations(
            new ClientTelemetry(telemetry?.Logger, telemetry?.TraceSource, WhiteListFlatFileTelemetry.SourceName, telemetry?.Metrics), _timeProvider);
    }

    /// <summary>
    /// Refreshes today's day (the Europe/Warsaw date), as <see cref="RefreshAsync(DateTime, CancellationToken)"/> does.
    /// </summary>
    /// <param name="cancellationToken">Cancels the refresh; the stores keep what they had.</param>
    /// <returns>What the refresh of today's day did (its info in the hot store, where it came from, the days the retention policy
    /// deleted), or the first error (see <see cref="RefreshAsync(DateTime, CancellationToken)"/>).</returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="InvalidOperationException">The retention policy returned <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default)
        => RefreshCoreAsync(WarsawCalendar.Today(_timeProvider), cancellationToken);

    /// <summary>
    /// Brings a day into the hot store (nothing to do when it has the day; from the archive store when it has the day's archive;
    /// otherwise downloaded, saved to the archive stores and imported), then applies the retention policy and the archive stores'
    /// limits (see the class remarks). A stored archive that fails its check is downloaded again or replaced by the day's previous
    /// archive, as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says.
    /// </summary>
    /// <param name="date">The day; only the date part is used. A download accepts at most tomorrow (Europe/Warsaw); the ministry keeps
    /// the last 30 days.</param>
    /// <param name="cancellationToken">Cancels the refresh; the stores keep what they had.</param>
    /// <returns>
    /// What the refresh did (<see cref="WhiteListFlatFileRefreshResult"/>: the day's info in the hot store, where the day came from, the
    /// days the retention policy deleted from the hot store, whether a damaged archive was replaced, and the damaged blocks of a day
    /// imported from a damaged archive), or the first error: the hot store's, the archive stores' or the archive format's; the
    /// download client's (e.g. a <see cref="WhiteListFlatFileNotPublishedError"/> before the day is published, a
    /// <see cref="WhiteListFlatFileRateLimitExceededError"/>, an <see cref="IntegrityCheckFailedError"/> of a damaged file); for a
    /// damaged stored archive that nothing replaced, the archive's <see cref="IntegrityCheckFailedError"/> or
    /// <see cref="SerializationError"/>, followed by the download's errors (by default); or a store's error from a delete after the import,
    /// which the import outlives.
    /// </returns>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="InvalidOperationException">The retention policy returned <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default)
        => RefreshCoreAsync(DateOnly.FromDateTime(date), cancellationToken);

    /// <summary>
    /// Brings a day back from the archive store into the hot store, through the archive format's decode (nothing to do when the hot
    /// store has the day), then applies the retention policy. A check never restores a day by itself: to check a past day, restore it,
    /// then call the verifier with that date. The default policy keeps restored days until the next new day arrives. An archive that
    /// fails its check is downloaded again (the ministry keeps the last 30 days) or replaced by the day's previous archive, as
    /// <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says.
    /// </summary>
    /// <param name="date">The day; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the restore; the stores keep what they had.</param>
    /// <returns>What the restore did (<see cref="WhiteListFlatFileRefreshResult"/>: the day's info in the hot store, where the day came
    /// from, the days the retention policy deleted, whether a damaged archive was replaced, and the damaged blocks of a day imported from
    /// a damaged archive); a <see cref="NotFoundError"/> when the
    /// archive store doesn't have the day; or the
    /// first other error: the stores', the archive format's (a <see cref="SerializationError"/> for an archive it doesn't recognize) or
    /// the download client's check of the archive (an <see cref="IntegrityCheckFailedError"/>). When the default download of a damaged
    /// archive fails too, the archive's error stays first and the download's errors follow it (an expired or unpublished day's are
    /// <see cref="NotFoundError"/>s too, so only the first error says whether the archive store has the day).</returns>
    /// <exception cref="InvalidOperationException">The refresher was created without an archive store, or the retention policy returned
    /// <see langword="null"/>.</exception>
    /// <exception cref="IOException">The download client's work directory or a built-in store's files can't be written or read (e.g. a
    /// full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write or read them.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default)
    {
        var archiveStore = _archiveStore ?? throw new InvalidOperationException("The refresher has no archive store to restore from.");

        return RestoreCoreAsync(DateOnly.FromDateTime(date), archiveStore, cancellationToken);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshCoreAsync(DateOnly day, CancellationToken cancellationToken)
    {
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.refresh");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var stored = await StoredDayAsync(day, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
            return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(stored.Errors, span));

        var info = stored.Value;
        Fetched fetchedDay;
        DateTime? added = null;
        if (info is null)
        {
            var fetched = await FetchAsync(day, span, cancellationToken).ConfigureAwait(false);
            if (fetched.IsFailure)
                return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(fetched.Errors, span));

            fetchedDay = fetched.Value;
            added = day.ToPublicDate();
        }
        else
        {
            span.SetTag("mf_white_list_flat_file.source", "hot_store");
            fetchedDay = new Fetched(info, WhiteListFlatFileRefreshSource.HotStore);
        }

        var limited = await ApplyLimitsAsync(day, added, cancellationToken).ConfigureAwait(false);
        return operation.Complete(limited.IsFailure
            ? Failed<WhiteListFlatFileRefreshResult>(limited.Errors, span)
            : OpenUrzednikResult.Success(fetchedDay.ToResult(limited.Value)));
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreCoreAsync(DateOnly day, IWhiteListFlatFileArchiveStore archiveStore,
        CancellationToken cancellationToken)
    {
        using var operation = _operations.StartOperation("mf_white_list_flat_file.refresh.restore");
        var span = operation.Span;
        span.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var stored = await StoredDayAsync(day, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
            return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(stored.Errors, span));

        var info = stored.Value;
        Fetched fetchedDay;
        DateTime? added = null;
        if (info is null)
        {
            var opened = await archiveStore.OpenAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure)
                return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(opened.Errors, span));

            OpenUrzednikResult<Fetched> restored;
            using (var archive = opened.Value)
                restored = await RestoreFromAsync(day, archiveStore, archive, span, cancellationToken).ConfigureAwait(false);
            if (restored.IsFailure)
                return operation.Complete(Failed<WhiteListFlatFileRefreshResult>(restored.Errors, span));

            fetchedDay = restored.Value;
            added = day.ToPublicDate();
        }
        else
        {
            span.SetTag("mf_white_list_flat_file.source", "hot_store");
            fetchedDay = new Fetched(info, WhiteListFlatFileRefreshSource.HotStore);
        }

        var trimmed = await TrimHotStoreAsync(added, WhiteListFlatFileRetentionReason.Restore, cancellationToken).ConfigureAwait(false);
        return operation.Complete(trimmed.IsFailure
            ? Failed<WhiteListFlatFileRefreshResult>(trimmed.Errors, span)
            : OpenUrzednikResult.Success(fetchedDay.ToResult(trimmed.Value)));
    }

    // The day's info when the hot store has the day (nothing to import), null when it doesn't (a NotFoundError), or the store's error.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo?>> StoredDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var stored = await _store.GetDayAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        if (stored.IsSuccess)
            return OpenUrzednikResult.Success<WhiteListFlatFileDayInfo?>(stored.Value);

        return stored.Errors[0] is NotFoundError
            ? OpenUrzednikResult.Success<WhiteListFlatFileDayInfo?>(null)
            : OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo?>(stored.Errors);
    }

    // From the cold cache when it has the day's archive, otherwise from the ministry.
    private async Task<OpenUrzednikResult<Fetched>> FetchAsync(DateOnly day, IOpenUrzednikSpan span, CancellationToken cancellationToken)
    {
        var coldCache = _coldCache;
        if (coldCache is not null)
        {
            var opened = await coldCache.OpenAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
            if (opened.IsSuccess)
            {
                using var stored = opened.Value;
                return await RestoreFromAsync(day, coldCache, stored, span, cancellationToken).ConfigureAwait(false);
            }

            if (opened.Errors[0] is not NotFoundError)
                return OpenUrzednikResult.Failure<Fetched>(opened.Errors);
        }

        span.SetTag("mf_white_list_flat_file.source", "download");
        var downloaded = await DownloadAsync(day, cancellationToken).ConfigureAwait(false);
        return downloaded.IsSuccess
            ? OpenUrzednikResult.Success(new Fetched(downloaded.Value, WhiteListFlatFileRefreshSource.Download))
            : OpenUrzednikResult.Failure<Fetched>(downloaded.Errors);
    }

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
            IReadOnlyList<OpenUrzednikError> failed = opened.Errors[0] is NotFoundError ? errors : [.. errors, .. opened.Errors];
            return await ImportDamagedAsync(day, store, failed, previousDamaged: false, span, cancellationToken).ConfigureAwait(false);
        }

        OpenUrzednikResult<WhiteListFlatFileDay> restored;
        using (var previous = opened.Value)
            restored = await OpenStoredAsync(day, previous, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
        {
            var previousDamaged = restored.Errors[0] is WhiteListFlatFileBlockDamagedError;
            return await ImportDamagedAsync(day, store, [.. errors, .. restored.Errors], previousDamaged, span, cancellationToken).ConfigureAwait(false);
        }

        // The damage, which stays the first error, is logged once the previous archive passed its check, inside the call's span (ADR-0015).
        _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null,
            "MF White List flat file archive of {date} in the archive store is damaged: {code}; the day came from {source}",
            "date", day.ToIso8601String(), "code", errors[0].Code, "source", "previous_archive");
        using var restoredDay = restored.Value;
        return Fetched.From(await ImportAsync(restoredDay, cancellationToken).ConfigureAwait(false), WhiteListFlatFileRefreshSource.PreviousArchive);
    }

    // The last resort after DamagedArchive's handling failed (#553, maintainer's decisions of 30.12.2026): a day the ministry no longer
    // keeps whose archive fails only on damaged blocks of its lists and indexes is imported with them into a built-in hot store, which
    // fails the lookups that would read them. The current archive first, else the previous one when its own check failed on a damaged
    // block; anything else, or a day the ministry still keeps, returns the errors so far.
    private async Task<OpenUrzednikResult<Fetched>> ImportDamagedAsync(DateOnly day, IWhiteListFlatFileArchiveStore store,
        IReadOnlyList<OpenUrzednikError> errors, bool previousDamaged, IOpenUrzednikSpan span, CancellationToken cancellationToken)
    {
        var expired = day.DayNumber < WarsawCalendar.Today(_timeProvider).DayNumber - WhiteListFlatFileErrorMapping.RetentionDays;
        if (!expired || _store is not (WhiteListFlatFileMemoryStore or WhiteListFlatFileDiskStore))
            return OpenUrzednikResult.Failure<Fetched>(errors);

        var date = day.ToPublicDate();
        if (errors[0] is WhiteListFlatFileBlockDamagedError)
        {
            var current = await store.OpenAsync(date, cancellationToken).ConfigureAwait(false);
            var imported = await ImportDamagedFromAsync(day, current, WhiteListFlatFileRefreshSource.Archive, span, cancellationToken).ConfigureAwait(false);
            if (imported.HasValue)
                return imported.GetValueOrDefault();
        }

        if (previousDamaged)
        {
            var previous = await store.OpenPreviousAsync(date, cancellationToken).ConfigureAwait(false);
            var imported = await ImportDamagedFromAsync(day, previous, WhiteListFlatFileRefreshSource.PreviousArchive, span, cancellationToken)
                .ConfigureAwait(false);
            if (imported.HasValue)
                return imported.GetValueOrDefault();
        }

        return OpenUrzednikResult.Failure<Fetched>(errors);
    }

    // Opens a stored archive again with its damaged blocks and imports the day: the import's outcome, or null when the store can't open
    // the archive, the format doesn't decode it, it holds the ministry's .7z (which can't be imported in part) or its binary day file is
    // damaged beyond the blocks of its lists and indexes.
    private async Task<OpenUrzednikResult<Fetched>?> ImportDamagedFromAsync(DateOnly day, OpenUrzednikResult<Stream> opened,
        WhiteListFlatFileRefreshSource source, IOpenUrzednikSpan span, CancellationToken cancellationToken)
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
        span.SetTag("mf_white_list_flat_file.source", sourceName);
        var imported = await ImportAsync(damagedDay, cancellationToken).ConfigureAwait(false);
        var damagedBlockCount = damagedDay.DamagedBlocks.LongLength;
        if (imported.IsSuccess)
        {
            // Logged once the day is in the hot store, inside the call's span (ADR-0015).
            span.SetTag("mf_white_list_flat_file.damaged_blocks", damagedBlockCount);
            _operations.Telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DamagedDayImported, null,
                "MF White List flat file of {date} imported from {source} with {damagedBlocks} damaged blocks; the lookups that read them fail",
                "date", day.ToIso8601String(), "source", sourceName, "damagedBlocks", damagedBlockCount);
        }

        return Fetched.From(imported, source, damagedBlockCount: damagedBlockCount);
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

    // Whether two rooted directory paths name one directory: full paths without a trailing separator, compared as the system does.
    private static bool SameDirectory(string left, string right)
        => string.Equals(FullDirectory(left), FullDirectory(right), DirectoryComparison);

    private static string FullDirectory(string path)
        => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static OpenUrzednikResult<T> Failed<T>(IReadOnlyList<OpenUrzednikError> errors, IOpenUrzednikSpan span)
    {
        span.RecordErrors(errors);
        return OpenUrzednikResult.Failure<T>(errors);
    }

    // The day a refresh or a restore brought into the hot store, and how; the result adds the days the retention policy deleted.
    private readonly record struct Fetched(WhiteListFlatFileDayInfo Day, WhiteListFlatFileRefreshSource Source, bool ReplacedDamagedArchive = false,
        long DamagedBlockCount = 0)
    {
        public static OpenUrzednikResult<Fetched> From(OpenUrzednikResult<WhiteListFlatFileDayInfo> imported, WhiteListFlatFileRefreshSource source,
            bool replacedDamagedArchive = false, long damagedBlockCount = 0)
            => imported.IsSuccess
                ? OpenUrzednikResult.Success(new Fetched(imported.Value, source, replacedDamagedArchive, damagedBlockCount))
                : OpenUrzednikResult.Failure<Fetched>(imported.Errors);

        public WhiteListFlatFileRefreshResult ToResult(IReadOnlyList<DateTime> deletedDays)
            => new(Day, Source, deletedDays, ReplacedDamagedArchive, DamagedBlockCount);
    }
}
