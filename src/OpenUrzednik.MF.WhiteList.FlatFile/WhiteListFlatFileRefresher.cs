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
/// <see cref="RestoreAsync"/> brings a past day back from the cold cache, e.g. for an audit; <see cref="RepairAsync"/> replaces a damaged
/// day of the hot store with a whole one. Each call is one attempt: retries over time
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
/// as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, in a refresh, in a restore and in a repair. By default
/// (<see cref="WhiteListFlatFileDamagedArchive.Redownload"/>) the day is downloaded again: its checked download replaces the damaged
/// archive, which the archive store keeps as the day's previous archive, and the day is imported from it. If the download fails, the
/// stored archive stays and the day's previous archive is restored when it passes its check. With
/// <see cref="WhiteListFlatFileDamagedArchive.KeepPrevious"/>, only the previous archive is tried. When neither restores the day and the
/// ministry archive store has the day's original <c>.7z</c>, the day of any date is restored from the original, checked in full (#628):
/// by default its encoding replaces the damaged archive, as a download's would (the archive store keeps the damaged one as the day's
/// previous archive, and the previous one that failed goes), and with <see cref="WhiteListFlatFileDamagedArchive.KeepPrevious"/> no
/// archive store changes. Otherwise the call returns the damaged archive's error followed by the errors of the steps that failed (the
/// download's, the previous archive's, the original's). No archive is deleted before a checked replacement is in place. A replaced
/// archive and a restore from the previous archive or the original are logged as <see cref="WhiteListFlatFileLogEvents.ArchiveDamaged"/>. The result's
/// <see cref="WhiteListFlatFileRefreshResult.Source"/> and the span's <c>mf_white_list_flat_file.source</c> tag tell where the day came
/// from: the hot store (<c>hot_store</c>), its archive (<c>archive</c>), a download (<c>download</c>), its previous archive
/// (<c>previous_archive</c>) or its original (<c>ministry_archive</c>). A failed call's tag keeps the last source it tried; a ministry
/// archive store that doesn't have the day (a <see cref="NotFoundError"/>) isn't one.
/// </para>
/// <para>
/// A day more than 30 days back in Warsaw, which the ministry no longer keeps, has a last resort (#553): when its archive fails its check
/// and <see cref="WhiteListFlatFileOptions.DamagedArchive"/>'s handling doesn't replace it (there is no previous archive, or it can't be
/// opened or fails its check too, and no original restores the day), and the archive (else the previous one) is the library's binary day
/// file with damage only in 4 KiB blocks of its lists and prefix indexes, the day is imported with those blocks into a
/// <see cref="WhiteListFlatFileMemoryStore"/> or a <see cref="WhiteListFlatFileDiskStore"/>, whose lookups that would read them return
/// <see cref="WhiteListFlatFileBlockDamagedError"/>. A disk store whose <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> isn't
/// <see cref="WhiteListFlatFileDamagedDay.Keep"/> doesn't take such a day, so the refresher doesn't try: when either archive failed on
/// a block (also one of the masks), it returns a <see cref="WhiteListFlatFileBlockDamagedError"/> that says so, followed by the errors
/// above, without reading the archive again, so a failure that a second read wouldn't find is refused too (the next attempt's check
/// still recovers from it). The result's
/// <see cref="WhiteListFlatFileRefreshResult.DamagedBlockCount"/> and the span's <c>mf_white_list_flat_file.damaged_blocks</c> tag count
/// the blocks, and <see cref="WhiteListFlatFileLogEvents.DamagedDayImported"/> is logged. When the archive's second read finds no damaged
/// block, the day is restored as usual (from the previous archive, logged as <see cref="WhiteListFlatFileLogEvents.ArchiveDamaged"/>). A
/// ministry's <c>.7z</c>, a damaged header, block table or masks, a day the ministry still keeps and another hot store keep the errors
/// above (behind the refusal above when a block failed).
/// </para>
/// <para>
/// A repair (#554) gets the day as above, but never comes to that last resort: only a whole day replaces the stored one, and until it
/// does the hot store keeps answering from the undamaged parts of the day it has. It applies no retention policy and no limits. The span's
/// <c>mf_white_list_flat_file.swap</c> tag tells how the day was replaced: in one swap (<c>replace</c>), by a store that implements
/// <see cref="IWhiteListFlatFileReplaceableStore"/>, or by a delete and an import (<c>delete_import</c>).
/// </para>
/// <para>
/// A failure (a returned error or an exception) keeps everything the stores had: a save that succeeded before it stays, and the next
/// refresh goes on from there. A failed save to the ministry archive store fails the refresh before the cold cache and the hot store
/// change, so the next refresh downloads the day again and saves the original then. A delete that fails after a successful import
/// doesn't undo the import: the refresh returns the store's error, and the next refresh tries again. Restores read the archive store;
/// they read the ministry archive store only for the original of a day whose archive failed its check and that neither a download nor
/// its previous archive restored (above), and a restore from the original doesn't write it.
/// </para>
/// <para>
/// The refresher is thread-safe, but two refreshes of one day at once both download it; the stores keep one copy. Local file-system
/// failures of the download client's work directory and of the built-in stores propagate as <see cref="IOException"/> or
/// <see cref="UnauthorizedAccessException"/> (ADR-0027).
/// </para>
/// </remarks>
public sealed partial class WhiteListFlatFileRefresher : IWhiteListFlatFileRefresher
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
    /// <see cref="WhiteListFlatFileOptions.MaxArchiveDays"/> 0 a refresh neither reads nor writes it; a restore and a repair still
    /// read it.</param>
    /// <param name="archiveFormat">What the cold cache keeps; <see langword="null"/> uses <see cref="WhiteListFlatFileBinaryArchiveFormat"/>.</param>
    /// <param name="retentionPolicy">Which hot days go after a refresh or a restore; <see langword="null"/> uses a
    /// <see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/> of <see cref="WhiteListFlatFileOptions.MaxStoreDays"/>.</param>
    /// <param name="ministryArchiveStore">A second archive store, for the ministry's original <c>.7z</c> of each downloaded day, kept
    /// unchanged (as <see cref="WhiteListFlatFileMinistryArchiveFormat"/> encodes it) up to
    /// <see cref="WhiteListFlatFileOptions.MaxMinistryArchiveDays"/>; <see langword="null"/> (the default) keeps none. It must be
    /// another store than <paramref name="archiveStore"/>, with a directory of its own: a default
    /// <see cref="WhiteListFlatFileDiskArchiveStore"/> uses the cold cache's default directory, so give it another one, e.g. an
    /// <c>originals</c> folder next to the cold cache's (<see cref="WhiteListFlatFileDiskArchiveStoreOptions.Directory"/>). The refresher
    /// reads it only to restore a day whose archive failed its check and that neither a download nor its previous archive restored (see
    /// the remarks).</param>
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
    /// archive, as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else by the day's original in the ministry archive
    /// store.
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
    /// <see cref="SerializationError"/>, followed by the errors of the download (by default), the previous archive and the original that
    /// failed too, and behind the refresher's
    /// <see cref="WhiteListFlatFileBlockDamagedError"/> when a disk store doesn't take a day with damaged blocks (see the remarks); or a
    /// store's error from a delete after the import, which the import outlives.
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
    /// <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says, or else by the day's original in the ministry archive store.
    /// </summary>
    /// <param name="date">The day; only the date part is used.</param>
    /// <param name="cancellationToken">Cancels the restore; the stores keep what they had.</param>
    /// <returns>What the restore did (<see cref="WhiteListFlatFileRefreshResult"/>: the day's info in the hot store, where the day came
    /// from, the days the retention policy deleted, whether a damaged archive was replaced, and the damaged blocks of a day imported from
    /// a damaged archive); a <see cref="NotFoundError"/> when the
    /// archive store doesn't have the day; or the
    /// first other error: the stores', the archive format's (a <see cref="SerializationError"/> for an archive it doesn't recognize) or
    /// the download client's check of the archive (an <see cref="IntegrityCheckFailedError"/>). When nothing replaces a damaged archive,
    /// its error stays first and the errors of the default download, the previous archive and the original that failed follow it (an
    /// expired or unpublished day's download errors are <see cref="NotFoundError"/>s too, so only the first error says whether the archive
    /// store has the day), except that the
    /// refresher's <see cref="WhiteListFlatFileBlockDamagedError"/> comes before them when a disk store doesn't take a day with damaged
    /// blocks (see the remarks).</returns>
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
            var fetched = await FetchAsync(day, _coldCache, new Call(span, IsRepair: false), cancellationToken).ConfigureAwait(false);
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
                restored = await RestoreFromAsync(day, archiveStore, archive, new Call(span, IsRepair: false), cancellationToken).ConfigureAwait(false);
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

    // From the archive store, if the call reads one, when it has the day's archive; otherwise from the ministry.
    private async Task<OpenUrzednikResult<Fetched>> FetchAsync(DateOnly day, IWhiteListFlatFileArchiveStore? archiveStore, Call call,
        CancellationToken cancellationToken)
    {
        if (archiveStore is not null)
        {
            var opened = await archiveStore.OpenAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
            if (opened.IsSuccess)
            {
                using var stored = opened.Value;
                return await RestoreFromAsync(day, archiveStore, stored, call, cancellationToken).ConfigureAwait(false);
            }

            if (opened.Errors[0] is not NotFoundError)
                return OpenUrzednikResult.Failure<Fetched>(opened.Errors);
        }

        call.Span.SetTag("mf_white_list_flat_file.source", "download");
        var downloaded = await DownloadAsync(day, call, cancellationToken).ConfigureAwait(false);
        return downloaded.IsSuccess
            ? OpenUrzednikResult.Success(new Fetched(downloaded.Value, WhiteListFlatFileRefreshSource.Download))
            : OpenUrzednikResult.Failure<Fetched>(downloaded.Errors);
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

    // The public call that brings a day in: its span, and whether it repairs the day, which the hot store then replaces (#554).
    private readonly record struct Call(IOpenUrzednikSpan Span, bool IsRepair);

    // The day a refresh, a restore or a repair brought into the hot store, and how; the result adds the days the retention policy deleted.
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
