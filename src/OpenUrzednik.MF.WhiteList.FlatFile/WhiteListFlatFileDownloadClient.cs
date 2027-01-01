using System.Buffers;
using System.Globalization;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.MF.WhiteList.FlatFile.Validation;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Gets one day of the MF White List flat file as a verified <see cref="WhiteListFlatFileDay"/> (ADR-0027): downloads the ministry's
/// daily 7z archive (<see cref="DownloadAsync(DateTime, CancellationToken)"/>), or opens an archive (<see cref="OpenArchiveAsync"/>) or a binary day file
/// (<see cref="OpenBinaryAsync"/>) kept elsewhere. Each method checks the data, decodes it into a working file in the work directory and
/// returns the day over that file; disposing the day deletes it.
/// </summary>
/// <remarks>
/// <para>
/// The ministry publishes one archive per calendar day (about 250 MB; a day's archive is generated the evening before and published
/// after midnight, Warsaw time) and keeps the last 30 days. Downloads may be limited: a block is lifted about midnight. Preparing a day
/// needs about 0.5 GB of free space in the work directory (the archive while it is decoded, and the working file).
/// </para>
/// <para>
/// The client is thread-safe and holds no open files between calls: concurrent calls use separate, uniquely named work files. The
/// <see cref="HttpClient"/> isn't changed.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileDownloadClient
{
    private const string ArchiveExtension = WhiteListFlatFileErrorMapping.ArchiveExtension;
    private const string DayFileExtension = BinaryDayFormat.FileExtension;
    private const string FileDateFormat = DayDate.Format;

    // As the shared HTTP layer's download buffer, small enough to stay off the large object heap: the chunks of CopyAsync and the buffer
    // of the file OpenWorkFile reads (the new work files have WorkFileBufferSize).
    private const int BufferSize = 81_920;

    // The buffer of a new work file, the archive the 7z decoder reads from: with the decoder's own 256 KiB buffer (ArchiveDecoder), it
    // decodes the real day in 12.3 s against 20.7 s with this file's 80 KiB (#462); neither buffer alone helps. The binary day file
    // written through the same method gets it too.
    internal const int WorkFileBufferSize = 1024 * 1024;

    private readonly RestRequestExecutor _connection;
    private readonly ClientTelemetry _telemetry;
    private readonly TimeProvider _timeProvider;
    private readonly bool _validatorSecondThread;
    private readonly bool _acceptOtherArchiveLayouts;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDownloadClient"/> class with the default settings: the ministry's
    /// directory <see cref="WhiteListFlatFileOptions.DefaultDownloadUrl"/> (or <see cref="HttpClient.BaseAddress"/>, when set), a
    /// 30-minute deadline for the whole download, and the default work directory (see <see cref="WhiteListFlatFileOptions.WorkDirectory"/>).
    /// </summary>
    /// <param name="httpClient">HTTP client used for the downloads. It isn't changed, so it can be shared with other code; its
    /// <see cref="HttpClient.Timeout"/> still limits the wait for the response headers.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The <see cref="HttpClient.BaseAddress"/> is invalid (see <see cref="WhiteListFlatFileOptions.DownloadUrl"/>).</exception>
    public WhiteListFlatFileDownloadClient(HttpClient httpClient)
        : this(httpClient, options: null, timeProvider: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDownloadClient"/> class.
    /// </summary>
    /// <param name="httpClient">HTTP client used for the downloads. It isn't changed, so it can be shared with other code; its
    /// <see cref="HttpClient.Timeout"/> still limits the wait for the response headers.</param>
    /// <param name="options">Download directory, deadline, work directory, how an archive is decoded (<see cref="WhiteListFlatFileOptions.DecodeMethod"/>,
    /// which the profile sets by default) and whether one of another layout is (<see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/>); <see langword="null"/> uses the defaults (see
    /// <see cref="WhiteListFlatFileOptions"/>). The options are validated here (<see cref="WhiteListFlatFileOptions.Validate"/>) and read
    /// once: later changes have no effect.</param>
    /// <param name="timeProvider">Clock used for "today" (Europe/Warsaw date) in the date check and the 404 mapping, the download deadline, the <c>RetryAfter</c>
    /// estimate of a 429 and the duration of untraced operations in the metrics; <see langword="null"/> uses <see cref="TimeProvider.System"/>.</param>
    /// <param name="telemetry">Logger, trace source and metrics; <see langword="null"/>, or a property left <see langword="null"/>, uses the
    /// default: no logging, and the <see cref="WhiteListFlatFileTelemetry.SourceName"/> <c>ActivitySource</c> and <c>Meter</c> on .NET 10 and
    /// later (none on the netstandard2.0 build: .NET Framework, .NET 8 and .NET 9) (ADR-0025).</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> or the <see cref="HttpClient.BaseAddress"/> is invalid (see
    /// <see cref="WhiteListFlatFileOptions.Validate"/>).</exception>
    /// <exception cref="InvalidOperationException">No <see cref="WhiteListFlatFileOptions.WorkDirectory"/> is set and the machine has no
    /// <see cref="Environment.SpecialFolder.LocalApplicationData"/> folder for the default one.</exception>
    public WhiteListFlatFileDownloadClient(HttpClient httpClient, WhiteListFlatFileOptions? options = null, TimeProvider? timeProvider = null,
        OpenUrzednikTelemetry? telemetry = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        options?.Validate();

        _timeProvider = timeProvider ?? TimeProvider.System;
        _validatorSecondThread = ProfileDefaults.ValidatorSecondThread(options ?? new WhiteListFlatFileOptions(), Environment.ProcessorCount);
        _telemetry = new ClientTelemetry(telemetry?.Logger, telemetry?.TraceSource, WhiteListFlatFileTelemetry.SourceName, telemetry?.Metrics);
        _connection = WhiteListFlatFileConnection.Create(httpClient, options, _telemetry, _timeProvider);
        // A conditional, not `?.` with `??`: removing the `??` operand of an int? would leave a mutant that can't compile (ADR-0028).
        MaxDownloadResumes = options is not null ? options.MaxDownloadResumes : WhiteListFlatFileConnection.DefaultMaxDownloadResumes;
        WorkDirectory = options?.WorkDirectory ?? DefaultWorkDirectory(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        Pipeline = PipelineFor(options, Environment.ProcessorCount);
        _acceptOtherArchiveLayouts = options is not null && options.AcceptOtherArchiveLayouts;
    }

    /// <summary>The directory the work files go to: the options' or the default one.</summary>
    internal string WorkDirectory { get; }

    /// <summary>How many times a download may resume (#457): the options' or the default 3.</summary>
    internal int MaxDownloadResumes { get; }

    /// <summary>The longest archive accepted, downloaded or opened; tests set a smaller one.</summary>
    internal long MaxArchiveLength { get; init; } = FlatFileLimits.MaxArchiveLength;

    /// <summary>The longest binary day file accepted; tests set a smaller one.</summary>
    internal long MaxBinaryLength { get; init; } = FlatFileLimits.MaxBinaryLength;

    /// <summary>Wraps each work file the client opens (the identity in production; tests make the I/O asynchronous).</summary>
    internal Func<Stream, Stream> WrapWorkFile { get; init; } = static stream => stream;

    /// <summary>Creates a new work file (its path, the options besides asynchronous I/O); tests record its flushes.</summary>
    internal Func<string, FileOptions, FileStream> CreateWorkFileStream { get; init; } = NewWorkFile;

    /// <summary>Runs after an archive was decoded into the working file (its path), before the file is checked; tests damage it there.</summary>
    internal Action<string>? AfterDecoding { get; init; }

    /// <summary>
    /// How the archive decoder runs the pipeline, or <see langword="null"/> for the single stream: from <see cref="WhiteListFlatFileOptions.DecodeMethod"/>
    /// and the profile (<see cref="ProfileDefaults.DecodeMethod"/>); tests set their own.
    /// </summary>
    internal ArchivePipelineSettings? Pipeline { get; init; }

    /// <summary>The archive decoder's buffer, limits and file wrapper (the defaults in production; tests make its writes asynchronous).</summary>
    internal DecoderSettings DecoderSettings { get; init; } = new();

    /// <summary>
    /// Downloads the archive of <paramref name="date"/> from the ministry (<c>yyyyMMdd.7z</c> under
    /// <see cref="WhiteListFlatFileOptions.DownloadUrl"/>), checks it and decodes it into a working file.
    /// </summary>
    /// <param name="date">The day of the file; only the date part is used (time of day and <see cref="DateTime.Kind"/> are ignored). At most
    /// tomorrow by the Europe/Warsaw calendar; the ministry keeps the last 30 days.</param>
    /// <param name="cancellationToken">Cancels the download and the decoding.</param>
    /// <returns>
    /// The verified day, or:
    /// <list type="bullet">
    /// <item><description>a <see cref="ValidationError{T}"/> of <see cref="DateTime"/> for a day after tomorrow (no request is sent);</description></item>
    /// <item><description>a <see cref="WhiteListFlatFileNotPublishedError"/> when the host has no archive of today or tomorrow yet, a
    /// <see cref="WhiteListFlatFileExpiredError"/> when the day is more than 30 days back, and an <c>HttpNotFoundError</c> for a 404 of a
    /// day in between;</description></item>
    /// <item><description>a <see cref="WhiteListFlatFileRateLimitExceededError"/> when the download limit is hit;</description></item>
    /// <item><description>the shared HTTP errors otherwise (<see cref="RequestTimeoutError"/> when the options' timeout ends the download,
    /// <see cref="ConnectionFailedError"/>, other statuses), and a <see cref="SerializationError"/> for an archive over 1 GiB
    /// or for a resume answered with a 206 that isn't the rest of the archive;</description></item>
    /// <item><description>the archive's errors: a <see cref="SerializationError"/> for an archive that can't be read or doesn't have the
    /// ministry's archive layout (unless <see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/> is set), a
    /// <see cref="WhiteListFlatFileDateMismatchError"/> for another day, and the other <see cref="IntegrityCheckFailedError"/> subclasses of
    /// this package for a checksum (the archive's, or the written day file's, which is checked before it is returned), the sort order or a
    /// limit.</description></item>
    /// </list>
    /// </returns>
    /// <exception cref="IOException">The work directory or a work file can't be created or written (e.g. a full disk).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not create or write the work directory or a work file.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileDay>> DownloadAsync(DateTime date, CancellationToken cancellationToken = default)
        => DownloadCoreAsync(date, kept: null, cancellationToken);

    /// <summary>
    /// Downloads a day as <see cref="DownloadAsync(DateTime, CancellationToken)"/> does and, when it succeeds, hands the verified archive
    /// over to <paramref name="kept"/> instead of deleting it, so the refresher can save the ministry's <c>.7z</c> (ADR-0027).
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileDay>> DownloadAsync(DateTime date, KeptArchive kept, CancellationToken cancellationToken)
        => DownloadCoreAsync(date, kept, cancellationToken);

    /// <summary>
    /// Opens a 7z archive of the ministry's format kept elsewhere (an archive store, a file): copies it into the work directory (a 7z
    /// archive needs random access), checks it and decodes it into a working file, as <see cref="DownloadAsync(DateTime, CancellationToken)"/> does.
    /// </summary>
    /// <param name="date">The day the archive should hold; only the date part is used. Any day is accepted.</param>
    /// <param name="archive">The archive, read from its current position to its end. It isn't disposed.</param>
    /// <param name="cancellationToken">Cancels the copy and the decoding.</param>
    /// <returns>The verified day, or a <see cref="SerializationError"/> for an archive over 1 GiB or one that can't be read or doesn't
    /// have the ministry's archive layout (unless <see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/> is set), a
    /// <see cref="WhiteListFlatFileDateMismatchError"/> for another day, and the other <see cref="IntegrityCheckFailedError"/> subclasses of
    /// this package for a checksum (the archive's, or the written day file's, which is checked before it is returned), the sort order or a
    /// limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="archive"/> isn't readable.</exception>
    /// <exception cref="IOException">The work directory or a work file can't be created or written (e.g. a full disk), or
    /// <paramref name="archive"/> can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not create or write the work directory or a work file.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenArchiveAsync(DateTime date, Stream archive, CancellationToken cancellationToken = default)
    {
        ThrowIfNotReadable(archive, nameof(archive));

        return OpenArchiveCoreAsync(date, archive, cancellationToken);
    }

    /// <summary>
    /// Opens a day kept in the library's binary day file (the binary archive format): copies it into the work directory and checks it
    /// before use: the header, the day, the length against the counts, the XXH128 of the header and the block table, the XXH3-64 of
    /// each 4 KiB block, the sort order of both lists, both prefix indexes and the masks.
    /// </summary>
    /// <param name="date">The day the file should hold; only the date part is used. Any day is accepted.</param>
    /// <param name="file">The binary day file, read from its current position to its end. It isn't disposed.</param>
    /// <param name="cancellationToken">Cancels the copy and the check.</param>
    /// <returns>The verified day, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/>,
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, <see cref="WhiteListFlatFileChecksumMismatchError"/>,
    /// <see cref="WhiteListFlatFileBlockDamagedError"/> or <see cref="WhiteListFlatFileNotSortedError"/>, or a
    /// <see cref="SerializationError"/> for a file longer than any valid day file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="file"/> isn't readable.</exception>
    /// <exception cref="IOException">The work directory or the working file can't be created or written (e.g. a full disk), or
    /// <paramref name="file"/> can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not create or write the work directory or the working file.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenBinaryAsync(DateTime date, Stream file, CancellationToken cancellationToken = default)
    {
        ThrowIfNotReadable(file, nameof(file));

        return OpenBinaryCoreAsync(date, file, acceptDamagedBlocks: false, cancellationToken);
    }

    /// <summary>
    /// Opens a binary day file as <see cref="OpenBinaryAsync"/> does, but accepts damaged blocks of its lists and prefix indexes, which the
    /// day records (<see cref="WhiteListFlatFileDay.DamagedBlocks"/>): the refresher's last resort for a day the ministry no longer keeps
    /// (#553). The header, the table, the masks and the zeros after them are checked as <see cref="OpenBinaryAsync"/> checks them; the
    /// order of the lists and the prefix indexes aren't (<see cref="BinaryDayValidator.ValidateDamagedAsync"/>).
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenDamagedBinaryAsync(DateTime date, Stream file, CancellationToken cancellationToken)
        => OpenBinaryCoreAsync(date, file, acceptDamagedBlocks: true, cancellationToken);

    /// <summary>
    /// The pipeline settings the options and the profile ask for, on a machine with <paramref name="processorCount"/> logical processors:
    /// the defaults for <see cref="WhiteListFlatFileDecodeMethod.Pipelined"/>, <see langword="null"/> for the single stream.
    /// </summary>
    internal static ArchivePipelineSettings? PipelineFor(WhiteListFlatFileOptions? options, int processorCount)
    {
        // No options: the Balanced profile's single stream.
        if (options is null)
            return null;

        return ProfileDefaults.DecodeMethod(options, processorCount) == WhiteListFlatFileDecodeMethod.Pipelined ? new ArchivePipelineSettings() : null;
    }

    /// <summary>
    /// The default work directory, under the user's local application data, never the temp folder (ADR-0027):
    /// <c>&lt;LocalApplicationData&gt;/OpenUrzednik/MF.WhiteList.FlatFile/work</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="localApplicationData"/> is empty: the machine has no such folder.</exception>
    internal static string DefaultWorkDirectory(string localApplicationData)
        => localApplicationData.Length == 0
            ? throw new InvalidOperationException(
                "The local application data folder isn't known on this machine; set WhiteListFlatFileOptions.WorkDirectory.")
            : Path.Join(localApplicationData, "OpenUrzednik", "MF.WhiteList.FlatFile", "work");

    /// <summary>
    /// Copies <paramref name="source"/> to its end into <paramref name="destination"/>, at most <paramref name="maxLength"/> bytes.
    /// </summary>
    /// <returns>The number of bytes copied, or -1 when <paramref name="source"/> is longer than <paramref name="maxLength"/> (the copy stops
    /// after at most one buffer more).</returns>
    internal static async Task<long> CopyAsync(Stream source, Stream destination, long maxLength, CancellationToken cancellationToken)
    {
        // No try/finally: a copy that throws leaves the buffer to the garbage collector instead of the pool, and the loop has no block
        // that mutation testing can only remove without an observable change (ADR-0028).
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        long length = 0;
        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;

            length += read;
            if (length > maxLength)
            {
                length = -1;
                break;
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        // Every read above was awaited to its end, so nothing writes into the buffer any more.
        // Stryker disable once Statement : equivalent, returning the buffer only lets the pool reuse it (ADR-0028)
        ArrayPool<byte>.Shared.Return(buffer);
        return length;
    }

    private static void ThrowIfNotReadable(Stream stream, string paramName)
    {
        ArgumentNullException.ThrowIfNull(stream, paramName);
        if (!stream.CanRead)
            throw new ArgumentException("The stream must be readable.", paramName);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> DownloadCoreAsync(DateTime date, KeptArchive? kept, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(date);
        using var operation = _connection.StartOperation("mf_white_list_flat_file.download.download");
        var traceSpan = operation.Span;
        traceSpan.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var validation = new WhiteListFlatFileDateValidator(nameof(date), day, WarsawCalendar.Today(_timeProvider)).Validate();
        if (validation.IsFailure)
        {
            if (_telemetry.Logger.IsEnabled(OpenUrzednikLogLevel.Debug))
                _telemetry.Logger.Log(OpenUrzednikLogLevel.Debug, WhiteListFlatFileEvents.ValidationFailed, null, "Validation failed for {operation}", "operation", nameof(DownloadAsync));
            traceSpan.RecordErrors(validation.Errors);
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileDay>(validation.Errors));
        }

        // Deleted when it is disposed, whatever happens: only the working file outlives the call, and the archive itself when a caller
        // keeps it.
        using var guard = new DisposeGuard<Stream>(CreateWorkFile(WorkFilePath(day, ArchiveExtension), FileOptions.DeleteOnClose));
        var archive = guard.Value;
        var download = await _connection.DownloadAsync(day.ToString(FileDateFormat, CultureInfo.InvariantCulture) + ArchiveExtension, archive,
            MaxArchiveLength, MaxDownloadResumes, cancellationToken).ConfigureAwait(false);
        if (download.IsFailure)
        {
            traceSpan.RecordErrors(download.Errors);
            return operation.Complete(OpenUrzednikResult.Failure<WhiteListFlatFileDay>(download.Errors));
        }

        traceSpan.SetTag("mf_white_list_flat_file.archive_length", download.Value.Length);
        var decoded = await DecodeArchiveAsync(nameof(DownloadAsync), archive, day, traceSpan, cancellationToken).ConfigureAwait(false);
        if (kept is not null && decoded.IsSuccess)
        {
            archive.Position = 0;
            kept.Keep(archive);
            guard.Release();
        }

        return operation.Complete(decoded);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenArchiveCoreAsync(DateTime date, Stream source, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(date);
        using var operation = _connection.StartOperation("mf_white_list_flat_file.download.open_archive");
        var traceSpan = operation.Span;
        traceSpan.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        using var archive = CreateWorkFile(WorkFilePath(day, ArchiveExtension), FileOptions.DeleteOnClose);
        var length = await CopyAsync(source, archive, MaxArchiveLength, cancellationToken).ConfigureAwait(false);
        if (length < 0)
        {
            return operation.Complete(Rejected(nameof(OpenArchiveAsync), [new SerializationError("The flat file's archive is longer than the limit.")],
                day, traceSpan));
        }

        traceSpan.SetTag("mf_white_list_flat_file.archive_length", length);
        return operation.Complete(await DecodeArchiveAsync(nameof(OpenArchiveAsync), archive, day, traceSpan, cancellationToken).ConfigureAwait(false));
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenBinaryCoreAsync(DateTime date, Stream source, bool acceptDamagedBlocks,
        CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(date);
        using var operation = _connection.StartOperation("mf_white_list_flat_file.download.open_binary");
        var traceSpan = operation.Span;
        traceSpan.SetTagIfRecording("mf_white_list_flat_file.date", day, static d => d.ToIso8601String());

        var path = WorkFilePath(day, DayFileExtension);
        var kept = false;
        try
        {
            // Closed when the try block ends, before the finally block can delete it; the day only keeps the path. The result is
            // returned from inside the block, so no local is assigned in it (/stryker section 5: removing the block stays compilable).
            using var disk = CreateWorkFileStream(path, FileOptions.None);
            using var file = WrapWorkFile(disk);
            var length = await CopyAsync(source, file, MaxBinaryLength, cancellationToken).ConfigureAwait(false);
            if (length < 0)
            {
                return operation.Complete(Rejected(nameof(OpenBinaryAsync), [new SerializationError("The flat file's binary day file is longer than the limit.")],
                    day, traceSpan));
            }

            // The copy goes from the operating system's cache to the disk before a store can rename it into place (#498), as the
            // archive's writer does with the file it writes (BinaryDayWriter).
#pragma warning disable CA1849 // FlushAsync empties only the stream's own buffer, not the operating system's; .NET has no asynchronous flush to the disk.
            disk.Flush(flushToDisk: true);
#pragma warning restore CA1849
            traceSpan.SetTag("mf_white_list_flat_file.file_length", length);
            file.Position = 0;
            var validated = acceptDamagedBlocks
                ? await BinaryDayValidator.ValidateDamagedAsync(file, day, _validatorSecondThread, cancellationToken).ConfigureAwait(false)
                : await BinaryDayValidator.ValidateAsync(file, day, _validatorSecondThread, cancellationToken).ConfigureAwait(false);
            kept = validated.IsSuccess;
            return operation.Complete(ToDay(nameof(OpenBinaryAsync), validated, path, day, traceSpan));
        }
        finally
        {
            // The working file becomes the day's only when it passed; a failed check, an I/O failure or the caller's cancellation deletes it.
            if (!kept)
                ArchiveDecoder.DeleteOutput(path);
        }
    }

    // The archive's decoder writes the working file and deletes it itself when the archive fails a check (ArchiveDecoder). The written
    // file is then checked as OpenBinaryAsync checks one, so every day the client returns, whatever its source, is a checked file.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> DecodeArchiveAsync(string operation, Stream archive, DateOnly day,
        IOpenUrzednikSpan traceSpan, CancellationToken cancellationToken)
    {
        var path = WorkFilePath(day, DayFileExtension);
        // A delegate only when the options accept another layout: by default the decoder refuses one, and no delegate or closure is
        // allocated (the lambda is in OtherLayout, so this method captures nothing).
        var otherLayout = _acceptOtherArchiveLayouts ? OtherLayout(operation, day, traceSpan) : null;
        var decoded = await ArchiveDecoder.DecodeAsync(archive, path, day, DecoderSettings, Pipeline, otherLayout, cancellationToken).ConfigureAwait(false);
        if (decoded.IsSuccess)
        {
            AfterDecoding?.Invoke(path);
            decoded = await ValidateWrittenAsync(path, day, cancellationToken).ConfigureAwait(false);
        }

        return ToDay(operation, decoded, path, day, traceSpan);
    }

    // Checks the working file the decoder wrote; a failed check, an I/O failure or the caller's cancellation deletes it.
    private async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateWrittenAsync(string path, DateOnly day, CancellationToken cancellationToken)
    {
        var kept = false;
        try
        {
            // Closed when the try block ends, before the finally block can delete it; returned from inside the block, as in
            // OpenBinaryCoreAsync, so removing the block stays compilable (/stryker section 5).
            using var file = OpenWorkFile(path);
            var validated = await BinaryDayValidator.ValidateAsync(file, day, _validatorSecondThread, cancellationToken).ConfigureAwait(false);
            kept = validated.IsSuccess;
            return validated;
        }
        finally
        {
            if (!kept)
                ArchiveDecoder.DeleteOutput(path);
        }
    }

    private OpenUrzednikResult<WhiteListFlatFileDay> ToDay(string operation, OpenUrzednikResult<BinaryDayInfo> checkedFile, string path, DateOnly day,
        IOpenUrzednikSpan traceSpan)
    {
        if (checkedFile.IsFailure)
            return Rejected(operation, checkedFile.Errors, day, traceSpan);

        var info = checkedFile.Value;
        traceSpan.SetTag("mf_white_list_flat_file.active_count", info.ActiveCount);
        traceSpan.SetTag("mf_white_list_flat_file.exempt_count", info.ExemptCount);
        // The result hands the day to the caller, who disposes it.
        using var guard = new DisposeGuard<WhiteListFlatFileDay>(new WhiteListFlatFileDay(path, info));
        var opened = OpenUrzednikResult.Success(guard.Value);
        guard.Release();
        return opened;
    }

    // While the operation's span is still current (ADR-0015). The day and the error code only: a file's errors carry no hash (ADR-0027).
    private OpenUrzednikResult<WhiteListFlatFileDay> Rejected(string operation, IReadOnlyList<OpenUrzednikError> errors, DateOnly day, IOpenUrzednikSpan traceSpan)
    {
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.FileRejected, null, "MF White List flat file of {date} rejected by {operation}: {code}",
            "date", day.ToIso8601String(), "operation", operation, "code", errors[0].Code);
        traceSpan.RecordErrors(errors);
        return OpenUrzednikResult.Failure<WhiteListFlatFileDay>(errors);
    }

    // The decoder's callback for an archive of another layout: in a method of its own, so only a call that accepts one allocates the
    // closure over the operation, the day and the span.
    private Action<string> OtherLayout(string operation, DateOnly day, IOpenUrzednikSpan traceSpan)
        => refusal => LayoutAccepted(operation, day, traceSpan, refusal);

    // An archive of another layout than the ministry's, decoded because the options accept it (#576): logged while the operation's span
    // is current (ADR-0015), with the day, the operation and the rule it breaks.
    private void LayoutAccepted(string operation, DateOnly day, IOpenUrzednikSpan traceSpan, string refusal)
    {
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveLayoutAccepted, null,
            "MF White List flat file of {date} accepted by {operation} in another archive layout: {refusal}",
            "date", day.ToIso8601String(), "operation", operation, "refusal", refusal);
        traceSpan.SetTag("mf_white_list_flat_file.layout_accepted", true);
    }

    // A new file of this call only: the work directory is created first; another call's files have other names.
    private Stream CreateWorkFile(string path, FileOptions options)
    {
        using var guard = new DisposeGuard<FileStream>(CreateWorkFileStream(path, options));
        var wrapped = WrapWorkFile(guard.Value);
        guard.Release();
        return wrapped;
    }

    private static FileStream NewWorkFile(string path, FileOptions options)
        => new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, WorkFileBufferSize, FileOptions.Asynchronous | options);

    // A file of this call that exists, for reading.
    private Stream OpenWorkFile(string path)
    {
        using var guard = new DisposeGuard<FileStream>(
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous));
        var wrapped = WrapWorkFile(guard.Value);
        guard.Release();
        return wrapped;
    }

    // <work>/<yyyyMMdd>-<32 hex digits><extension>, unique per call; creates the work directory.
    private string WorkFilePath(DateOnly day, string extension)
    {
        var directory = WorkDirectory;
        Directory.CreateDirectory(directory);
        return Path.Join(directory, day.ToString(FileDateFormat, CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + extension);
    }
}
