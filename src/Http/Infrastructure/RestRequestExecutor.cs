using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Transport.Http;

namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// Sends requests to a REST/JSON API and turns every response into an <see cref="OpenUrzednikResult{TValue}"/> (ADR-0031, ADR-0019).
/// For provider authors; applications use the provider clients.
/// </summary>
/// <remarks>
/// Requests use absolute URIs built from <see cref="BaseAddress"/>, so the <see cref="HttpClient"/> is never changed and can be shared.
/// Failures during normal execution are returned: non-success statuses, empty or malformed JSON, a body over a download's limit,
/// connection failures and timeouts. Only caller cancellation throws <see cref="OperationCanceledException"/>, and a download's
/// destination stream throws its own exceptions. An invalid argument, a programmer error, throws from the call itself, before
/// the method returns a task (#452).
/// </remarks>
internal sealed class RestRequestExecutor
{
    // The number of characters read from an error response body (ErrorResponseContext.ReadMessageAsync, 400 messages).
    internal const int MaxServerMessageLength = 500;

    // A download copies the body as bytes, whatever its media type.
    private const string AnyMediaType = "*/*";
    // The size of a download's copy buffer, rented from the shared pool: Stream.CopyToAsync's default.
    private const int DownloadBufferSize = 81920;
    // The range unit of Accept-Ranges and Content-Range that a resume needs (RFC 9110, 14.1; compared ignoring case).
    private const string ByteRangeUnit = "bytes";

    // Timers can fire up to one system clock tick (about 15.6 ms on Windows) before their due time.
    internal static readonly TimeSpan TimerResolution = TimeSpan.FromMilliseconds(16);
    // A Last-Modified is a strong validator only when at least this long before the response's Date (RFC 9110, 13.1.5).
    private static readonly TimeSpan MinValidatorAge = TimeSpan.FromSeconds(1);

    private readonly HttpClient _httpClient;
    private readonly TimeSpan? _timeout;
    private readonly RestProviderProfile _profile;
    private readonly ClientTelemetry _telemetry;
    private readonly TimeProvider _timeProvider;
    private readonly string _spanName;
    // The span's server.address and server.port: request paths are relative, so the authority is the base address's.
    // Computed once (Uri.IdnHost allocates); the port is boxed once, because SetTag stores an object.
    private readonly string _serverAddress;
    private readonly object _serverPort;
    // The base address as text, for display paths only: its path (url.path) and the whole URI (status-error messages).
    // Built on first use, so a provider without display paths never pays for them.
    private string? _basePath;
    private string? _baseUri;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestRequestExecutor"/> class.
    /// </summary>
    /// <param name="httpClient">The HTTP client. It isn't changed.</param>
    /// <param name="baseAddress">Absolute base address of the API, ending with <c>/</c>. Request paths are resolved against it.</param>
    /// <param name="profile">The provider's names and error mapping override.</param>
    /// <param name="timeout">
    /// Deadline for one request, including reading the body, on <paramref name="timeProvider"/>. <see langword="null"/> uses <see cref="HttpClient.Timeout"/>, on the real clock;
    /// <see cref="Timeout.InfiniteTimeSpan"/> removes this deadline. <see cref="HttpClient.Timeout"/> still limits the wait for the headers.
    /// </param>
    /// <param name="telemetry">Logger, trace source and metrics; <see langword="null"/> for no-op telemetry.</param>
    /// <param name="timeProvider">Clock for <paramref name="timeout"/>, <c>Retry-After</c> dates and the duration of an operation without a span that reports one; <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/>, <paramref name="baseAddress"/> or <paramref name="profile"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="baseAddress"/> isn't absolute.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> isn't positive, isn't at most <see cref="int.MaxValue"/> milliseconds, and isn't <see cref="Timeout.InfiniteTimeSpan"/>.</exception>
    public RestRequestExecutor(HttpClient httpClient, Uri baseAddress, RestProviderProfile profile, TimeSpan? timeout = null,
        ClientTelemetry? telemetry = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentNullException.ThrowIfNull(profile);
        if (!baseAddress.IsAbsoluteUri)
            throw new ArgumentException($"The base address must be absolute: {baseAddress}", nameof(baseAddress));
        if (!RestOptions.IsValidTimeout(timeout))
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout must be positive and at most int.MaxValue ms, or Timeout.InfiniteTimeSpan.");

        _httpClient = httpClient;
        BaseAddress = baseAddress;
        _profile = profile;
        _timeout = timeout;
        _telemetry = telemetry ?? new ClientTelemetry();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _spanName = profile.Name + ".http.get";
        _serverAddress = baseAddress.IdnHost;
        _serverPort = baseAddress.Port;
    }

    /// <summary>
    /// Gets the base address request paths are resolved against.
    /// </summary>
    public Uri BaseAddress { get; }

    /// <summary>
    /// Starts one client operation: its trace span and, while the operation-duration metric is enabled, its measurement
    /// with the provider's short name and this executor's <c>server.address</c> and <c>server.port</c> (ADR-0025).
    /// </summary>
    /// <param name="operationName">The operation's span name, e.g. <c>nbp.gold.latest</c>.</param>
    /// <returns>The scope; the caller completes it with its result and disposes it.</returns>
    internal OperationScope StartOperation(string operationName)
    {
        var span = _telemetry.TraceSource.StartSpan(operationName);
        var metrics = _telemetry.Metrics;
        if (metrics.IsEnabled(OperationMeasurement.InstrumentName))
            return new OperationScope(span, new OperationMeasurement(operationName, _profile.Name, _serverAddress, _serverPort, metrics, _timeProvider));
        // Only a recording span needs to know whether the operation completed (to mark it failed); a span nobody records costs nothing.
        return span.IsRecording ? new OperationScope(span, new OperationCompletion()) : new OperationScope(span);
    }

    /// <summary>
    /// Gets the request deadline: the timeout passed to the constructor when set, otherwise <see cref="HttpClient.Timeout"/>.
    /// It also covers reading the body, which <see cref="HttpClient.Timeout"/> doesn't with <see cref="HttpCompletionOption.ResponseHeadersRead"/>.
    /// <see langword="null"/> means no deadline.
    /// </summary>
    public TimeSpan? Timeout => Finite(_timeout ?? _httpClient.Timeout);

    private static TimeSpan? Finite(TimeSpan timeout)
        => timeout == System.Threading.Timeout.InfiniteTimeSpan ? null : timeout;

    // The clock of the request deadline: the client's for the timeout passed to the constructor. The fallback, HttpClient.Timeout,
    // runs on the real clock, as HttpClient applies it to the headers.
    private TimeProvider DeadlineClock => _timeout.HasValue ? _timeProvider : TimeProvider.System;

    /// <summary>
    /// Sends a GET request for <paramref name="relativePath"/>, resolved against <see cref="BaseAddress"/>, and deserializes the JSON body.
    /// A leading <c>/</c> is ignored, so the path never replaces the base address path (e.g. <c>/api/</c>).
    /// </summary>
    /// <typeparam name="TDto">The type of the deserialized body.</typeparam>
    /// <param name="relativePath">The path relative to <see cref="BaseAddress"/>.</param>
    /// <param name="typeInfo">Source-generated metadata for <typeparamref name="TDto"/>.</param>
    /// <param name="cancellationToken">Cancels the request; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The deserialized body, or the errors of a failed request.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="relativePath"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/> or <paramref name="typeInfo"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    public Task<OpenUrzednikResult<TDto>> GetAsync<TDto>(string relativePath, JsonTypeInfo<TDto> typeInfo, CancellationToken cancellationToken = default)
    {
        // Not async, so an invalid argument throws from the call instead of faulting the task (#452).
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(typeInfo);
        return GetCoreAsync(relativePath, null, typeInfo, cancellationToken);
    }

    /// <summary>
    /// Sends a GET request for <paramref name="relativePath"/>, like <see cref="GetAsync{TDto}(string, JsonTypeInfo{TDto}, CancellationToken)"/>,
    /// for a request whose path or query carries personal identifiers or secrets (ADR-0025, ADR-0019). <paramref name="displayPath"/> replaces
    /// the request URI everywhere the executor writes it: the <c>url.path</c> tag (the base address path plus the display path, without its query),
    /// logs, error messages and <see cref="ErrorResponseContext.RequestPath"/> (the base address plus the display path).
    /// The default mapping of a 400 leaves out the server's message, which may echo the identifier; a provider that needs it reads it in
    /// <see cref="RestProviderProfile.MapErrorAsync"/> through <see cref="ErrorResponseContext.ReadMessageAsync"/> and masks it.
    /// </summary>
    /// <typeparam name="TDto">The type of the deserialized body.</typeparam>
    /// <param name="relativePath">The path relative to <see cref="BaseAddress"/>, sent as given.</param>
    /// <param name="displayPath">
    /// The path and query written to telemetry and messages, in the same form as <paramref name="relativePath"/>: a route template
    /// (e.g. <c>search/nip/{nip}</c>, preferred for <c>url.path</c>) or the path with each identifier masked.
    /// </param>
    /// <param name="typeInfo">Source-generated metadata for <typeparamref name="TDto"/>.</param>
    /// <param name="cancellationToken">Cancels the request; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The deserialized body, or the errors of a failed request.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="relativePath"/> or <paramref name="displayPath"/> is empty or white space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/>, <paramref name="displayPath"/> or <paramref name="typeInfo"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    public Task<OpenUrzednikResult<TDto>> GetAsync<TDto>(string relativePath, string displayPath, JsonTypeInfo<TDto> typeInfo, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(typeInfo);
        return GetCoreAsync(relativePath, displayPath, typeInfo, cancellationToken);
    }

    // displayPath is null when the request URI carries nothing to hide: then nothing is allocated for display. The arguments are
    // checked by the caller; a token cancelled before the call cancels the task, as the task-based asynchronous pattern asks.
    private async Task<OpenUrzednikResult<TDto>> GetCoreAsync<TDto>(string relativePath, string? displayPath, JsonTypeInfo<TDto> typeInfo, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var requestUri = new Uri(BaseAddress, relativePath.TrimStart('/'));
        using var traceSpan = StartRequestSpan(requestUri, displayPath);

        // Expected failures are returned as errors; this only marks the span when something unexpected escapes,
        // without catching it (ADR-0031 forbids catch (Exception)). A cancelled call counts too, as for the operation's span and metric
        // (ADR-0025) and HttpClient's own metric.
        var completed = false;
        try
        {
            var result = await SendAndReadAsync(requestUri, displayPath ?? relativePath, displayPath, typeInfo, traceSpan, cancellationToken).ConfigureAwait(false);
            completed = true;
            return result;
        }
        finally
        {
            if (!completed)
                MarkUnexpectedException(traceSpan);
        }
    }

    private async Task<OpenUrzednikResult<TDto>> SendAndReadAsync<TDto>(Uri requestUri, string messagePath, string? displayPath, JsonTypeInfo<TDto> typeInfo, IOpenUrzednikSpan traceSpan, CancellationToken cancellationToken)
    {
        var timeout = Timeout;

        using var request = CreateRequest(requestUri, MediaTypeNames.Application.Json, displayPath, out var displayUri);
        using var deadline = new RequestDeadline(timeout, DeadlineClock, cancellationToken);
        var requestToken = deadline.Token;

        var sendResult = await SendAsync(request, messagePath, timeout, traceSpan, requestToken, cancellationToken).ConfigureAwait(false);
        if (!sendResult.TryGetValue(out var sentResponse))
            return OpenUrzednikResult.Failure<TDto>(sendResult.Errors);

        using var response = sentResponse;
        TagStatusCode(traceSpan, response);

        if (!response.IsSuccessStatusCode)
            return await MapErrorResponseAsync(response, requestUri, displayUri, traceSpan, requestToken, cancellationToken).ConfigureAwait(false);

        try
        {
            // .NET Framework leaves Content null when there is no body; ReadJsonAsync handles that.
            var dto = await response.Content.ReadJsonAsync(typeInfo, requestToken).ConfigureAwait(false);
            return dto is not null ? OpenUrzednikResult.Success(dto) : EmptyResponseFailure<TDto>(messagePath, traceSpan);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The limit is known only when the deadline cancelled the read: an app's content or stream may cancel it itself.
            return TimeoutFailure(requestToken.IsCancellationRequested ? timeout : null, messagePath, traceSpan, ex);
        }
        catch (JsonException ex)
        {
            return DeserializationFailure<TDto>(messagePath, traceSpan, ex);
        }
        catch (HttpRequestException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
        catch (IOException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
        catch (InvalidOperationException ex)
        {
            // ReadFromJsonAsync throws this when the response declares a charset it can't decode.
            return DecodingFailure<TDto>(messagePath, traceSpan, ex);
        }
        catch (InvalidDataException ex)
        {
            // A compressed body that can't be decompressed (AutomaticDecompression): GZipStream and DeflateStream throw this, not an IOException.
            return DecodingFailure<TDto>(messagePath, traceSpan, ex);
        }
    }

    /// <summary>
    /// Sends a GET request for <paramref name="relativePath"/>, resolved against <see cref="BaseAddress"/> as by
    /// <see cref="GetAsync{TDto}(string, JsonTypeInfo{TDto}, CancellationToken)"/>, and copies the body to <paramref name="destination"/>
    /// as it arrives, through one pooled buffer, never holding the whole body in memory. The request sends <c>Accept: */*</c>, and
    /// uses the same span, error mapping and logs as <c>GetAsync</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Timeout"/> covers the whole download, the body and every resume included: set it to cover the largest body at the
    /// slowest expected speed. A <c>Content-Length</c> above <paramref name="maxLength"/>, or a body that grows past it (the bytes of
    /// every request counted), is a <see cref="SerializationError"/>, returned before the bytes over the limit are written. A broken
    /// connection while the body streams, or a body shorter than its <c>Content-Length</c>, is a <see cref="ConnectionFailedError"/>,
    /// and the deadline a <see cref="RequestTimeoutError"/>.
    /// </para>
    /// <para>
    /// A broken body resumes (#457) when <paramref name="maxResumes"/> allows another resume, the broken request wrote at least one
    /// byte but not all of the body, <paramref name="destination"/> can seek, and the <c>200</c> the bytes came from had a
    /// <c>Content-Length</c>, <c>Accept-Ranges: bytes</c> and a strong validator: a strong <c>ETag</c>, or else, with no <c>ETag</c> at
    /// all, a <c>Last-Modified</c> at least one second before its <c>Date</c> (RFC 9110, 13.1.5). The resume asks for the rest with
    /// <c>Range</c> and <c>If-Range</c>, at once and within the same deadline. A <c>206</c> for exactly the rest is appended, and one
    /// that ends before the rest does broke too; a <c>200</c> means the body changed, so it replaces the bytes written (the destination
    /// is set back to where the body started and truncated there); any other <c>206</c> is a <see cref="SerializationError"/>, and
    /// nothing of it is written. A <c>206</c> whose body runs past its <c>Content-Range</c> is one too, and the read that runs past
    /// isn't written.
    /// A resume that fails returns its own error; with no resume left, the last <see cref="ConnectionFailedError"/> is returned. Each
    /// request has its own span, a resume with <c>http.request.resend_count</c>.
    /// </para>
    /// <para>
    /// The writes to <paramref name="destination"/> take <paramref name="cancellationToken"/>, not the deadline, and its exceptions
    /// propagate unchanged (e.g. <see cref="IOException"/> for a full disk, <see cref="UnauthorizedAccessException"/>,
    /// <see cref="NotSupportedException"/>): the destination is the caller's stream, not the transport. On any failure the destination
    /// may hold part of the body, which the caller discards or truncates. Nothing is written to it before the response's status is known.
    /// </para>
    /// </remarks>
    /// <param name="relativePath">The path relative to <see cref="BaseAddress"/>.</param>
    /// <param name="destination">The writable stream the body is copied to, from its current position. It isn't flushed or disposed.</param>
    /// <param name="maxLength">The largest body accepted, in bytes.</param>
    /// <param name="maxResumes">How many times a broken body may resume; 0 for none.</param>
    /// <param name="cancellationToken">Cancels the request; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The number of bytes copied and the last response's validators, or the errors of a failed request.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="relativePath"/> is empty or white space, or <paramref name="destination"/> isn't writable.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/> or <paramref name="destination"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength"/> isn't positive, or <paramref name="maxResumes"/> is negative.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    public Task<OpenUrzednikResult<RestDownload>> DownloadAsync(string relativePath, Stream destination, long maxLength, int maxResumes = 0, CancellationToken cancellationToken = default)
    {
        // Not async, so an invalid argument throws from the call instead of faulting the task (#452).
        ThrowIfInvalidDownload(relativePath, destination, maxLength, maxResumes);
        return DownloadCoreAsync(relativePath, null, destination, maxLength, maxResumes, cancellationToken);
    }

    /// <summary>
    /// Downloads <paramref name="relativePath"/>, like <see cref="DownloadAsync(string, Stream, long, int, CancellationToken)"/>, for a request
    /// whose path or query carries personal identifiers or secrets: <paramref name="displayPath"/> replaces the request URI everywhere the
    /// executor writes it, as in <see cref="GetAsync{TDto}(string, string, JsonTypeInfo{TDto}, CancellationToken)"/>.
    /// </summary>
    /// <param name="relativePath">The path relative to <see cref="BaseAddress"/>, sent as given.</param>
    /// <param name="displayPath">The path and query written to telemetry and messages, in the same form as <paramref name="relativePath"/>.</param>
    /// <param name="destination">The writable stream the body is copied to, from its current position. It isn't flushed or disposed.</param>
    /// <param name="maxLength">The largest body accepted, in bytes.</param>
    /// <param name="maxResumes">How many times a broken body may resume; 0 for none.</param>
    /// <param name="cancellationToken">Cancels the request; cancellation throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The number of bytes copied and the last response's validators, or the errors of a failed request.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="relativePath"/> or <paramref name="displayPath"/> is empty or white space, or <paramref name="destination"/> isn't writable.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="relativePath"/>, <paramref name="displayPath"/> or <paramref name="destination"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxLength"/> isn't positive, or <paramref name="maxResumes"/> is negative.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
    public Task<OpenUrzednikResult<RestDownload>> DownloadAsync(string relativePath, string displayPath, Stream destination, long maxLength, int maxResumes = 0, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayPath);
        ThrowIfInvalidDownload(relativePath, destination, maxLength, maxResumes);
        return DownloadCoreAsync(relativePath, displayPath, destination, maxLength, maxResumes, cancellationToken);
    }

    // The checks both DownloadAsync overloads make before they create the task.
    private static void ThrowIfInvalidDownload(string relativePath, Stream destination, long maxLength, int maxResumes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        if (maxLength <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength), maxLength, "The limit must be positive.");
        if (maxResumes < 0)
            throw new ArgumentOutOfRangeException(nameof(maxResumes), maxResumes, "The number of resumes can't be negative.");
    }

    // The arguments are checked by the caller (ThrowIfInvalidDownload); a token cancelled before the call cancels the task, as in GetCoreAsync.
    private async Task<OpenUrzednikResult<RestDownload>> DownloadCoreAsync(string relativePath, string? displayPath, Stream destination, long maxLength, int maxResumes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var requestUri = new Uri(BaseAddress, relativePath.TrimStart('/'));
        var timeout = Timeout;
        // One deadline for every request of the download: a resume adds no time (#457).
        using var deadline = new RequestDeadline(timeout, DeadlineClock, cancellationToken);
        var target = new DownloadTarget
        {
            RequestUri = requestUri,
            MessagePath = displayPath ?? relativePath,
            DisplayPath = displayPath,
            Destination = destination,
            MaxLength = maxLength,
            MaxResumes = maxResumes,
            Timeout = timeout,
            RequestToken = deadline.Token,
        };

        DownloadResume? resume = null;
        for (var resendCount = 0; ; resendCount++)
        {
            // One span per request, as OpenTelemetry's HTTP client conventions have it for a resend.
            using var traceSpan = StartRequestSpan(requestUri, displayPath);
            // Only while recording: the Activity adapter boxes the int (#345).
            if (resendCount > 0 && traceSpan.IsRecording)
                traceSpan.SetTag("http.request.resend_count", resendCount);

            // As in GetCoreAsync: marks the span when something unexpected escapes (a destination failure, the caller's cancellation).
            var completed = false;
            DownloadAttempt attempt;
            try
            {
                attempt = await SendAndCopyAsync(target, resume, traceSpan, cancellationToken).ConfigureAwait(false);
                completed = true;
            }
            finally
            {
                if (!completed)
                    MarkUnexpectedException(traceSpan);
            }

            resume = attempt.Next;
            if (!resume.HasValue)
                return attempt.Result;
        }
    }

    // One request of a download: the first, or the resume of a body that broke (#457).
    private async Task<DownloadAttempt> SendAndCopyAsync(DownloadTarget target, DownloadResume? resume, IOpenUrzednikSpan traceSpan, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(target.RequestUri, AnyMediaType, target.DisplayPath, out var displayUri);
        // HasValue and GetValueOrDefault, not a pattern variable, so that mutation testing checks the resume (ADR-0028).
        if (resume.HasValue)
        {
            var from = resume.GetValueOrDefault();
            request.Headers.Range = new RangeHeaderValue(from.Position, null);
            request.Headers.IfRange = from.Validator;
        }

        var sendResult = await SendAsync(request, target.MessagePath, target.Timeout, traceSpan, target.RequestToken, cancellationToken).ConfigureAwait(false);
        if (!sendResult.TryGetValue(out var sentResponse))
            return OpenUrzednikResult.Failure<RestDownload>(sendResult.Errors);

        using var response = sentResponse;
        TagStatusCode(traceSpan, response);

        // As in GetAsync: nothing is written to the destination before the status is known.
        if (!response.IsSuccessStatusCode)
            return await MapErrorResponseAsync(response, target.RequestUri, displayUri, traceSpan, target.RequestToken, cancellationToken).ConfigureAwait(false);

        return await CopyResponseAsync(target, response, resume, traceSpan, cancellationToken).ConfigureAwait(false);
    }

    // Copies a success response's body to the destination: after the bytes written so far when it is the 206 that continues them,
    // else as the whole body.
    private async Task<DownloadAttempt> CopyResponseAsync(DownloadTarget target, HttpResponseMessage response, DownloadResume? resume, IOpenUrzednikSpan traceSpan, CancellationToken cancellationToken)
    {
        // .NET Framework leaves Content null when there is no body: no declared length, and ReadBodyStreamAsync reads it as empty.
        var content = response.Content;
        var declaredLength = content?.Headers.ContentLength;
        var start = StartCopy(target, response, resume, traceSpan);
        if (!start.TryGetValue(out var position))
            return OpenUrzednikResult.Failure<RestDownload>(start.Errors);

        var opened = await OpenBodyAsync(content!, target.MessagePath, target.Timeout, traceSpan, target.RequestToken, cancellationToken).ConfigureAwait(false);
        // A body that can't be opened wrote nothing, so there is nothing to resume.
        if (!opened.TryGetValue(out var openedBody))
            return OpenUrzednikResult.Failure<RestDownload>(opened.Errors);

        using var body = openedBody;
        // Where the body must end in the destination: a 206 at its Content-Range's end (the position is 0 for any other response), a
        // 200 at its Content-Length when it has one.
        var end = position > 0 ? resume.GetValueOrDefault().Length : declaredLength;
        var buffer = ArrayPool<byte>.Shared.Rent(DownloadBufferSize);
        var length = position;
        while (true)
        {
            var chunk = await ReadChunkAsync(body, buffer, target.MessagePath, target.Timeout, traceSpan, target.RequestToken, cancellationToken).ConfigureAwait(false);
            if (!chunk.TryGetValue(out var read))
                return Broken(chunk.Errors, length, position, resume, response, target);
            if (read == 0)
                break;

            length += read;
            // A 206 that runs past its Content-Range isn't the rest it claimed to be; the 200's Content-Length checked the end against
            // the limit, so this comes first. A 200 longer than its Content-Length is copied, as before #457.
            if (position > 0 && length > end.GetValueOrDefault())
                return RangeOverrun(target.MessagePath, resume.GetValueOrDefault(), traceSpan);
            if (length > target.MaxLength)
                return BodyTooLarge(target.MessagePath, target.MaxLength, traceSpan);

            // Outside ReadChunkAsync's catches: the destination is the caller's stream, so its exceptions propagate (ADR-0031 maps only
            // the transport's). The caller's token, not the deadline: a write the deadline cancelled would throw instead of returning
            // the timeout, which the next read returns.
            await target.Destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        // A body that ends before its Content-Length, or a 206 before its Content-Range's end, broke as a reset connection does (#457);
        // .NET's own response stream throws for a short Content-Length.
        if (end.HasValue && length < end.GetValueOrDefault())
            return Broken(ShortBody(target.MessagePath, length - position, end.GetValueOrDefault() - position, traceSpan).Errors, length, position, resume, response, target);

        // Only after a complete copy: on a failure, a read the deadline abandoned may still write into the buffer (netstandard2.0's
        // WaitAsync, HttpPolyfills), so the buffer is left to the garbage collector instead of going back to the pool.
        // Stryker disable once Statement : equivalent, returning the buffer only lets the pool reuse it (ADR-0028)
        ArrayPool<byte>.Shared.Return(buffer);

        var headers = response.Headers;
        return OpenUrzednikResult.Success(new RestDownload(length, headers.ETag?.ToString(), content?.Headers.LastModified, AcceptsByteRanges(headers)));
    }

    // Where a success response's body goes: after the bytes written so far for the 206 that continues them (its Content-Range must be
    // exactly the rest), else from the body's first byte (a 200 to a resume means the body changed, so it replaces the bytes written).
    private OpenUrzednikResult<long> StartCopy(DownloadTarget target, HttpResponseMessage response, DownloadResume? resume, IOpenUrzednikSpan traceSpan)
    {
        var content = response.Content;
        var from = resume.GetValueOrDefault();
        if (resume.HasValue && response.StatusCode == HttpStatusCode.PartialContent)
        {
            var range = content?.Headers.ContentRange;
            if (!IsRestOfBody(range, from))
                return RangeMismatch(target.MessagePath, range, from, traceSpan);
            return OpenUrzednikResult.Success(from.Position);
        }

        if (resume.HasValue)
            Restart(target.Destination, from.Position);
        var declaredLength = content?.Headers.ContentLength;
        if (declaredLength.GetValueOrDefault() > target.MaxLength)
            return BodyTooLarge(target.MessagePath, target.MaxLength, traceSpan);
        return OpenUrzednikResult.Success(0L);
    }

    // Whether a 206's Content-Range is the rest of the body from the resume's position. The position is at least 1 and the length
    // more, so a range without a start, an end or a length (`bytes */100`, `bytes 5-9/*`) never matches.
    private static bool IsRestOfBody(ContentRangeHeaderValue? range, DownloadResume resume)
    {
        if (range is null || !string.Equals(range.Unit, ByteRangeUnit, StringComparison.OrdinalIgnoreCase))
            return false;

        var length = resume.Length;
        return range.From.GetValueOrDefault() == resume.Position && range.To.GetValueOrDefault() == length - 1 && range.Length.GetValueOrDefault() == length;
    }

    // A 200 to a resume: the destination goes back to where the body started, and the bytes written after it go.
    private static void Restart(Stream destination, long written)
    {
        var start = destination.Position - written;
        destination.Position = start;
        destination.SetLength(start);
    }

    // A body that broke (`errors`) with `length` bytes in the destination, `position` of them from earlier responses. It resumes when
    // every condition of #457 holds; otherwise its failure is the download's.
    private static DownloadAttempt Broken(IReadOnlyList<OpenUrzednikError> errors, long length, long position, DownloadResume? resume, HttpResponseMessage response, DownloadTarget target)
    {
        var failure = OpenUrzednikResult.Failure<RestDownload>(errors);
        // Only a broken connection, after this response wrote something, with a resume left, into a destination that can seek.
        if (errors[0] is not ConnectionFailedError || length == position)
            return failure;

        var resumesLeft = resume.HasValue ? resume.GetValueOrDefault().ResumesLeft : target.MaxResumes;
        if (resumesLeft == 0 || !target.Destination.CanSeek)
            return failure;

        // A 200 starts a body of its own, which its own headers must allow to resume.
        if (position == 0)
            return new DownloadAttempt(failure, FirstResume(response, length, resumesLeft));

        // A 206 continues the body of the resume it answered, unless all of it arrived before the connection broke: a resume would ask
        // for a range past the end.
        var from = resume.GetValueOrDefault();
        if (length == from.Length)
            return failure;
        return new DownloadAttempt(failure, new DownloadResume(length, from.Length, from.Validator, resumesLeft - 1));
    }

    // The resume of a 200's body: only with a Content-Length that the bytes written haven't reached (a resume would ask for a range
    // past the end), Accept-Ranges: bytes and a strong validator (#457).
    private static DownloadResume? FirstResume(HttpResponseMessage response, long length, int resumesLeft)
    {
        // The response wrote bytes, so it has content on every target.
        var contentHeaders = response.Content.Headers;
        var declaredLength = contentHeaders.ContentLength;
        if (!declaredLength.HasValue || length >= declaredLength.GetValueOrDefault() || !AcceptsByteRanges(response.Headers))
            return null;

        var validator = StrongValidator(response.Headers, contentHeaders);
        return validator is null ? null : new DownloadResume(length, declaredLength.GetValueOrDefault(), validator, resumesLeft - 1);
    }

    // The If-Range value of a response (RFC 9110, 13.1.5): its ETag when strong, none when weak (a client with an entity tag may not
    // send a date), else its Last-Modified when at least one second before its Date, else none.
    private static RangeConditionHeaderValue? StrongValidator(HttpResponseHeaders headers, HttpContentHeaders contentHeaders)
    {
        var eTag = headers.ETag;
        if (eTag is not null)
            return eTag.IsWeak ? null : new RangeConditionHeaderValue(eTag);

        var lastModified = contentHeaders.LastModified;
        var date = headers.Date;
        return lastModified.HasValue && date.HasValue && date.GetValueOrDefault() - lastModified.GetValueOrDefault() >= MinValidatorAge
            ? new RangeConditionHeaderValue(lastModified.GetValueOrDefault())
            : null;
    }

    // A 206 to a resume whose Content-Range isn't the rest of the body: nothing of it is written (#457).
    private OpenUrzednikResult RangeMismatch(string messagePath, ContentRangeHeaderValue? range, DownloadResume resume, IOpenUrzednikSpan traceSpan)
    {
        var actual = range is null ? "none" : range.ToString();
        var length = resume.Length;
        return RangeFailure(messagePath, traceSpan, string.Create(CultureInfo.InvariantCulture,
            $"{_profile.DisplayName} response from {messagePath} has Content-Range {actual}, not bytes {resume.Position}-{length - 1}/{length}."));
    }

    // A 206 whose body runs past its Content-Range, the rest of the body: the chunk past it isn't written (#457).
    private OpenUrzednikResult RangeOverrun(string messagePath, DownloadResume resume, IOpenUrzednikSpan traceSpan)
    {
        var length = resume.Length;
        return RangeFailure(messagePath, traceSpan, string.Create(CultureInfo.InvariantCulture,
            $"{_profile.DisplayName} response from {messagePath} runs past its Content-Range bytes {resume.Position}-{length - 1}/{length}."));
    }

    private OpenUrzednikResult RangeFailure(string messagePath, IOpenUrzednikSpan traceSpan, string message)
    {
        // No log event of its own, as for BodyTooLarge (ADR-0025).
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} isn't the rest of the body requested",
            "provider", _profile.Name, "path", messagePath);
        traceSpan.SetTag("error.type", SerializationError.ErrorCode);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Range mismatch");
        return new SerializationError(message);
    }

    // A body shorter than its Content-Length: the connection broke, as .NET's own response stream reports with an IOException.
    private OpenUrzednikResult ShortBody(string messagePath, long received, long declaredLength, IOpenUrzednikSpan traceSpan)
        => NetworkFailure(messagePath, traceSpan, new IOException(string.Create(CultureInfo.InvariantCulture, $"The response ended after {received} of {declaredLength} bytes.")));

    // Opens a download's body stream, bounded by the request token: like a read, it can fail with the connection or the deadline.
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The body stream goes to the caller inside the result.")]
    private async ValueTask<OpenUrzednikResult<Stream>> OpenBodyAsync(HttpContent content, string messagePath, TimeSpan? timeout, IOpenUrzednikSpan traceSpan, CancellationToken requestToken, CancellationToken cancellationToken)
    {
        try
        {
            return OpenUrzednikResult.Success(await content.ReadBodyStreamAsync(requestToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The limit is known only when the deadline cancelled the read, as in SendAndReadAsync.
            return TimeoutFailure(requestToken.IsCancellationRequested ? timeout : null, messagePath, traceSpan, ex);
        }
        catch (HttpRequestException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
        catch (IOException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
    }

    // Reads the next part of a download's body into the whole buffer, bounded by the request token; 0 at the end of the body.
    private async ValueTask<OpenUrzednikResult<int>> ReadChunkAsync(Stream body, byte[] buffer, string messagePath, TimeSpan? timeout, IOpenUrzednikSpan traceSpan, CancellationToken requestToken, CancellationToken cancellationToken)
    {
        try
        {
            return OpenUrzednikResult.Success(await body.ReadAsync(buffer.AsMemory(), requestToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            return TimeoutFailure(requestToken.IsCancellationRequested ? timeout : null, messagePath, traceSpan, ex);
        }
        catch (HttpRequestException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
        catch (IOException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
        catch (InvalidDataException ex)
        {
            // A compressed body that can't be decompressed (AutomaticDecompression), as in SendAndReadAsync.
            return DecodingFailure<int>(messagePath, traceSpan, ex);
        }
    }

    // A download's body over its limit: declared by Content-Length, or found while it streams.
    private OpenUrzednikResult BodyTooLarge(string messagePath, long maxLength, IOpenUrzednikSpan traceSpan)
    {
        // No log event of its own: a new RestLogEvents id would add a public constant to every provider's log events (ADR-0025).
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} exceeds {limit} bytes",
            "provider", _profile.Name, "path", messagePath, "limit", maxLength);
        traceSpan.SetTag("error.type", SerializationError.ErrorCode);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Body exceeds limit");
        return new SerializationError(string.Create(CultureInfo.InvariantCulture, $"{_profile.DisplayName} response from {messagePath} exceeds the limit of {maxLength} bytes."));
    }

    // Whether the response says the resource accepts byte ranges (Accept-Ranges: bytes; range units are case-insensitive, RFC 9110).
    private static bool AcceptsByteRanges(HttpResponseHeaders headers)
    {
        foreach (var unit in headers.AcceptRanges)
        {
            if (string.Equals(unit, ByteRangeUnit, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    // OpenTelemetry HTTP client semantic conventions (ADR-0025): the address the client was given, before any DelegatingHandler
    // rewrites it. server.port is always set, as .NET 9+ does. GetAsync and DownloadAsync share the span.
    private IOpenUrzednikSpan StartRequestSpan(Uri requestUri, string? displayPath)
    {
        var traceSpan = _telemetry.TraceSource.StartSpan(_spanName);
        traceSpan.SetTag("http.request.method", HttpMethod.Get.Method);
        traceSpan.SetTag("server.address", _serverAddress);
        traceSpan.SetTag("server.port", _serverPort);
        // Built only while recording: both values allocate (#345).
        if (traceSpan.IsRecording)
            traceSpan.SetTag("url.path", displayPath is null ? requestUri.AbsolutePath : DisplayUrlPath(displayPath));
        return traceSpan;
    }

    private static void MarkUnexpectedException(IOpenUrzednikSpan traceSpan)
    {
        traceSpan.SetTag("error.type", OperationScope.OtherErrorType);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Unexpected exception");
    }

    // The GET request. The display URI replaces the request URI in status errors and in the DI package's HttpClient logging (ADR-0017).
    private HttpRequestMessage CreateRequest(Uri requestUri, string mediaType, string? displayPath, out string? displayUri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(mediaType));

        displayUri = null;
        if (displayPath is not null)
        {
            displayUri = DisplayUri(displayPath);
            DisplayUriRequestOption.Set(request, displayUri);
        }

        return request;
    }

    // Called by GetAsync and DownloadAsync once the response is in a `using`. Not async, so it adds no state machine on the hot path.
    private static void TagStatusCode(IOpenUrzednikSpan traceSpan, HttpResponseMessage response)
    {
        // Only while recording: the Activity adapter boxes the int (#345).
        if (traceSpan.IsRecording)
            traceSpan.SetTag("http.response.status_code", (int)response.StatusCode);
    }

    // A success body that can't be decoded: an unknown charset, or a compressed body that can't be decompressed.
    private OpenUrzednikResult<TDto> DecodingFailure<TDto>(string messagePath, IOpenUrzednikSpan traceSpan, Exception exception)
    {
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, exception, "Failed to decode {provider} response from {path}", "provider", _profile.Name, "path", messagePath);
        traceSpan.RecordException(exception);
        traceSpan.SetTag("error.type", SerializationError.ErrorCode);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Deserialization failed");
        return OpenUrzednikResult.Failure<TDto>(new SerializationError($"Error when decoding response from {messagePath}", exception));
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "The response goes to the caller inside the result, and the caller disposes it.")]
    private async Task<OpenUrzednikResult<HttpResponseMessage>> SendAsync(HttpRequestMessage request, string messagePath, TimeSpan? deadline, IOpenUrzednikSpan traceSpan, CancellationToken requestToken, CancellationToken cancellationToken)
    {
        // HttpClient.Timeout runs on the real clock, so ElapsedLimit measures on TimeProvider.System, not on the client's clock.
        var started = TimeProvider.System.GetTimestamp();
        try
        {
#pragma warning disable RS0030 // ADR-0019: the one HttpClient.SendAsync call of the REST providers; every request goes through here.
            var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, requestToken)
                .ConfigureAwait(false);
#pragma warning restore RS0030
            return OpenUrzednikResult.Success(response);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            return TimeoutFailure(ElapsedLimit(deadline, started, requestToken), messagePath, traceSpan, ex);
        }
        catch (HttpRequestException ex)
        {
            return NetworkFailure(messagePath, traceSpan, ex);
        }
    }

    // Names only a limit known to have elapsed. The request deadline cancels requestToken. HttpClient.Timeout counts when at least
    // that long went by on the real clock, which it runs on (.NET Framework gives it no inner TimeoutException).
    // Anything shorter, e.g. a resilience handler's timeout or a connect timeout, is a limit we don't know.
    private TimeSpan? ElapsedLimit(TimeSpan? deadline, long started, CancellationToken requestToken)
    {
        if (requestToken.IsCancellationRequested)
            return deadline;

        // HasValue, not `is { } clientTimeout`, so that mutation testing checks which limit is named: see the constructor (ADR-0028).
        var clientTimeout = Finite(_httpClient.Timeout);
        return clientTimeout.HasValue && LimitElapsed(TimeProvider.System.GetElapsedTime(started), clientTimeout.GetValueOrDefault()) ? clientTimeout : null;
    }

    // Whether a limit counts as elapsed: its timer may fire up to TimerResolution early, so an elapsed time that close counts too.
    // A function of its own so the boundary is tested exactly, without a real clock.
    internal static bool LimitElapsed(TimeSpan elapsed, TimeSpan limit) => elapsed + TimerResolution >= limit;

    // The caller's token is not cancelled, so the cancellation came from the request deadline, HttpClient.Timeout
    // or a handler's own timeout; timeout is null when the limit isn't known.
    private OpenUrzednikResult TimeoutFailure(TimeSpan? timeout, string messagePath, IOpenUrzednikSpan traceSpan, OperationCanceledException exception)
    {
        if (timeout is null)
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RequestTimedOut, exception, "{provider} request to {path} timed out",
                "provider", _profile.Name, "path", messagePath);
        else
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RequestTimedOut, exception, "{provider} request to {path} timed out after {timeout}",
                "provider", _profile.Name, "path", messagePath, "timeout", timeout);
        var error = new RequestTimeoutError(
            timeout is null
                ? $"{_profile.DisplayName} request to {messagePath} timed out."
                : string.Create(CultureInfo.InvariantCulture, $"{_profile.DisplayName} did not respond to {messagePath} within {timeout}."),
            timeout, exception);
        traceSpan.RecordException(exception);
        traceSpan.SetTag("error.type", error.Code);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Timeout");
        return error;
    }

    // A DNS, TLS or connection failure, or a broken body read, is a ConnectionFailedError. A resilience handler's rejection (open circuit
    // breaker, rate limiter) also arrives as an HttpRequestException, marked by the DI package, and stays a ServiceUnavailableError.
    // The exception passes through unchanged (.claude/rules/http.md): .NET's messages name the host, not the path, and an exception an
    // app's own handler throws is the app's to keep free of identifiers.
    private OpenUrzednikResult NetworkFailure(string messagePath, IOpenUrzednikSpan traceSpan, Exception exception)
    {
        var rejected = ResilienceRejection.IsRejection(exception);
        if (rejected)
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RequestRejected, exception, "{provider} request to {path} was rejected", "provider", _profile.Name, "path", messagePath);
        else
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ConnectionFailed, exception, "{provider} could not be reached for {path}", "provider", _profile.Name, "path", messagePath);
        OpenUrzednikError error = rejected
            ? new ServiceUnavailableError($"{_profile.DisplayName} request to {messagePath} was rejected: {exception.Message}", exception: exception)
            : new ConnectionFailedError($"{_profile.DisplayName} could not be reached for {messagePath}: {exception.Message}", exception);
        traceSpan.RecordException(exception);
        traceSpan.SetTag("error.type", error.Code);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, rejected ? "Rejected" : "Network failure");
        return error;
    }

    private async Task<OpenUrzednikResult> MapErrorResponseAsync(HttpResponseMessage response, Uri requestUri, string? displayUri, IOpenUrzednikSpan traceSpan, CancellationToken requestToken, CancellationToken cancellationToken)
    {
        // The URI the executor sent, not the response's RequestUri: a DelegatingHandler may add a secret to it (an API key in the query).
        var path = displayUri ?? RedactUri(requestUri);
        var delay = response.StatusCode == HttpStatusCode.TooManyRequests ? GetDelay(response, _timeProvider) : null;

        // The body can be read only once, so the override and the default mapping share one read.
        Task<string?>? messageTask = null;
        Task<string?> ReadMessageOnceAsync() => messageTask ??= ReadServerMessageAsync(response, requestToken, cancellationToken);

        // Locals and `is not null`, not pattern variables, so that mutation testing checks this code: see the constructor (ADR-0028).
        var mapErrorAsync = _profile.MapErrorAsync;
        if (mapErrorAsync is not null)
        {
            var context = new ErrorResponseContext(response, path, delay, ReadMessageOnceAsync, requestToken);
            var customError = await mapErrorAsync(context).ConfigureAwait(false);
            if (customError is not null)
            {
                _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ErrorResponse, null, "{provider} returned status {status} for {path}",
                    "provider", _profile.Name, "status", (int)response.StatusCode, "path", path);
                traceSpan.RecordError(customError);
                return customError;
            }
        }

        // A display path means the request carries identifiers, which a 400's server message may echo (ADR-0019).
        var result = await MapDefaultErrorAsync(response, path, delay, traceSpan, displayUri is null ? ReadMessageOnceAsync : null).ConfigureAwait(false);
        traceSpan.SetTag("error.type", result.Errors[0].Code);
        return result;
    }

    // readMessageAsync is null when a 400's server message must be left out. Only a 400 reads the body; the other statuses map
    // synchronously.
    private async Task<OpenUrzednikResult> MapDefaultErrorAsync(HttpResponseMessage response, string path, TimeSpan? delay, IOpenUrzednikSpan traceSpan, Func<Task<string?>>? readMessageAsync)
    {
        if (response.StatusCode != HttpStatusCode.BadRequest)
            return MapStatusError(response, path, delay, traceSpan);

        var serverMessage = readMessageAsync is null ? null : await readMessageAsync().ConfigureAwait(false);
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.BadRequest, null, "{provider} rejected the request to {path}", "provider", _profile.Name, "path", path);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Bad request");
        var displayName = _profile.DisplayName;
        return new HttpBadRequestError(
            serverMessage is null
                ? $"{displayName} rejected the request to {path}."
                : $"{displayName} rejected the request to {path}: {serverMessage}",
            response.StatusCode);
    }

    private OpenUrzednikResult MapStatusError(HttpResponseMessage response, string path, TimeSpan? delay, IOpenUrzednikSpan traceSpan)
    {
        var statusCode = (int)response.StatusCode;
        var logger = _telemetry.Logger;
        var displayName = _profile.DisplayName;
        var name = _profile.Name;

        // Before the switch: on netstandard2.0, HttpStatusCode.TooManyRequests is a polyfilled property, not a constant for a case label.
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            if (logger.IsEnabled(OpenUrzednikLogLevel.Warning))
            {
                if (delay.HasValue)
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RateLimited, null, "{provider} rate limit hit, retry after {delay}.", "provider", name, "delay", delay);
                else
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RateLimited, null, "{provider} rate limit hit.", "provider", name);
            }
            traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Rate limited");
            return new HttpRateLimitExceededError("Too many requests.", delay, response.StatusCode);
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                {
                    if (logger.IsEnabled(OpenUrzednikLogLevel.Debug))
                        logger.Log(OpenUrzednikLogLevel.Debug, RestLogEvents.NotFound, null, "{provider} resource not found: {path}.", "provider", name, "path", path);
                    traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Not found");
                    return new HttpNotFoundError($"Resource at {path} was not found.", response.StatusCode);
                }
            case HttpStatusCode.RequestTimeout:
                {
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RequestTimeoutStatus, null, "{provider} timed out on {path} with status {status}", "provider", name, "path", path, "status", statusCode);
                    traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Timeout");
                    return new HttpRequestTimeoutError(string.Create(CultureInfo.InvariantCulture, $"{displayName} timed out on {path} with status {statusCode}."), response.StatusCode);
                }
            case HttpStatusCode.Unauthorized:
            case HttpStatusCode.Forbidden:
                {
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.Unauthorized, null, "{provider} denied access to {path} with status {status}", "provider", name, "path", path, "status", statusCode);
                    traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Unauthorized");
                    return new HttpUnauthorizedError(string.Create(CultureInfo.InvariantCulture, $"{displayName} denied access to {path} with status {statusCode}."), response.StatusCode);
                }
            case >= HttpStatusCode.InternalServerError:
                {
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ServiceUnavailable, null, "{provider} is unavailable, status {status}", "provider", name, "status", statusCode);
                    traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Service unavailable");
                    return new HttpServiceUnavailableError(string.Create(CultureInfo.InvariantCulture, $"{displayName} is unavailable, status {statusCode}."), response.StatusCode);
                }
            default:
                {
                    logger.Log(OpenUrzednikLogLevel.Warning, RestLogEvents.UnexpectedStatus, null, "{provider} returned unexpected status {status}", "provider", name, "status", statusCode);
                    traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Unexpected status");
                    return new HttpUnknownError(string.Create(CultureInfo.InvariantCulture, $"{displayName} returned unexpected status {statusCode}."), response.StatusCode);
                }
        }
    }

    private OpenUrzednikResult<TDto> EmptyResponseFailure<TDto>(string messagePath, IOpenUrzednikSpan traceSpan)
    {
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, RestLogEvents.EmptyResponse, null, "{provider} returned an empty response for {path}", "provider", _profile.Name, "path", messagePath);
        traceSpan.SetTag("error.type", SerializationError.ErrorCode);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Empty response");
        return OpenUrzednikResult.Failure<TDto>(new SerializationError($"{_profile.DisplayName} returned an empty response for {messagePath}."));
    }

    private OpenUrzednikResult<TDto> DeserializationFailure<TDto>(string messagePath, IOpenUrzednikSpan traceSpan, JsonException exception)
    {
        _telemetry.Logger.Log(OpenUrzednikLogLevel.Error, RestLogEvents.DeserializationFailed, exception, "Failed to deserialize {provider} response from {path}", "provider", _profile.Name, "path", messagePath);
        traceSpan.RecordException(exception);
        traceSpan.SetTag("error.type", SerializationError.ErrorCode);
        traceSpan.SetStatus(OpenUrzednikSpanStatus.Error, "Deserialization failed");
        return OpenUrzednikResult.Failure<TDto>(new SerializationError($"Error when deserializing response from {messagePath}", exception));
    }

    /// <summary>
    /// Reads the plain-text message an API returns with an error response (e.g. NBP's <c>400 BadRequest - Błędny zakres dat</c>).
    /// At most <see cref="MaxServerMessageLength"/> characters are read, so a large body (e.g. an HTML page from a proxy) is not buffered.
    /// Returns <see langword="null"/> when there is no body or it can't be read, because the message is only extra context.
    /// </summary>
    private async Task<string?> ReadServerMessageAsync(HttpResponseMessage response, CancellationToken requestToken, CancellationToken cancellationToken)
    {
        // .NET Framework leaves Content null when there is no body.
        if (response.Content is null)
            return null;

        var buffer = new char[MaxServerMessageLength];
        var length = 0;
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(requestToken).ConfigureAwait(false);
            // .NET Framework: a consumed stream is closed, and a reader over it throws ArgumentException ("Stream was not readable").
            if (!stream.CanRead)
            {
                LogUnreadableBody(null);
                return null;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            // The same loop as `while (length < buffer.Length && (read = await …) > 0)`, written so that mutation testing can check it
            // (ADR-0028): with the assignment inside the condition, one mutant leaves `read` unassigned and Stryker skips the whole
            // method, and `<` would leave an equivalent `<=` mutant. A read never fills past the buffer, so `!=` stops at the same point.
            while (length != buffer.Length)
            {
                var read = await reader.ReadAsync(buffer.AsMemory(length), requestToken).ConfigureAwait(false);
                if (read == 0)
                    break;
                length += read;
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnreadableBody(ex);
            return null;
        }
        catch (HttpRequestException ex)
        {
            LogUnreadableBody(ex);
            return null;
        }
        catch (IOException ex)
        {
            LogUnreadableBody(ex);
            return null;
        }
        catch (InvalidOperationException ex)
        {
            // .NET: an app handler already consumed the network stream ("The stream was already consumed"), or the content was
            // disposed underneath (ObjectDisposedException).
            LogUnreadableBody(ex);
            return null;
        }
        catch (InvalidDataException ex)
        {
            // A compressed body that can't be decompressed (AutomaticDecompression).
            LogUnreadableBody(ex);
            return null;
        }

        return ToServerMessage(buffer, length);
    }

    // The trimmed text read, or null when it is empty. A cut between the two halves of a surrogate pair would leave invalid UTF-16,
    // which a JSON parser rejects, so a trailing high surrogate of a full buffer is dropped.
    private static string? ToServerMessage(char[] buffer, int length)
    {
        if (length == buffer.Length && char.IsHighSurrogate(buffer[length - 1]))
            length--;

        var message = new string(buffer, 0, length).Trim();
        return message.Length == 0 ? null : message;
    }

    // The url.path of a display path: the base address path, then the display path without leading '/' and without its query.
    private string DisplayUrlPath(string displayPath)
    {
        var start = SkipLeadingSlashes(displayPath);
        var query = displayPath.IndexOf('?', start);
        var end = query < 0 ? displayPath.Length : query;
        // Stryker disable once Assignment : equivalent, ??= only caches the base path; assigning it on every call gives the same text
        return string.Concat((_basePath ??= BaseAddress.AbsolutePath).AsSpan(), displayPath.AsSpan(start, end - start));
    }

    // The status-error path of a display path: the base address without user info, then the display path without leading '/', as
    // GetAsync resolves it.
    // Stryker disable once Assignment : equivalent, ??= only caches the base address text; assigning it on every call gives the same text
    private string DisplayUri(string displayPath)
        => string.Concat((_baseUri ??= RedactUri(BaseAddress)).AsSpan(), displayPath.AsSpan(SkipLeadingSlashes(displayPath)));

    // An absolute URI for messages and logs: scheme, host, port and path, without user info, and its query as "?*" (ADR-0025: no secrets),
    // as the DI package's HttpClient logging writes it (ADR-0017).
    internal static string RedactUri(Uri uri)
    {
        var authority = uri.IsDefaultPort ? uri.Host : string.Concat(uri.Host, ":", uri.Port.ToString(CultureInfo.InvariantCulture));
        return uri.Query.Length > 1
            ? string.Concat(uri.Scheme, "://", authority, uri.AbsolutePath, "?*")
            : string.Concat(uri.Scheme, "://", authority, uri.AbsolutePath);
    }

    private static int SkipLeadingSlashes(string path)
    {
        var start = 0;
        while (start < path.Length && path[start] == '/')
            start++;
        return start;
    }

    private void LogUnreadableBody(Exception? exception)
    {
        if (_telemetry.Logger.IsEnabled(OpenUrzednikLogLevel.Debug))
            _telemetry.Logger.Log(OpenUrzednikLogLevel.Debug, RestLogEvents.ErrorBodyUnreadable, exception, "Could not read {provider} error response body.", "provider", _profile.Name);
    }

    private static TimeSpan? GetDelay(HttpResponseMessage response, TimeProvider timeProvider)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
            return null;

        if (retryAfter.Delta.HasValue)
            return retryAfter.Delta.Value;

        if (retryAfter.Date.HasValue)
        {
            var responseDate = response.Headers.Date ?? timeProvider.GetUtcNow();
            return retryAfter.Date.Value - responseDate;
        }

        return null;
    }

    // What every request of one download shares (#457).
    private readonly struct DownloadTarget
    {
        public Uri RequestUri { get; init; }

        public string MessagePath { get; init; }

        public string? DisplayPath { get; init; }

        public Stream Destination { get; init; }

        public long MaxLength { get; init; }

        public int MaxResumes { get; init; }

        public TimeSpan? Timeout { get; init; }

        public CancellationToken RequestToken { get; init; }
    }

    // One request of a download: its result, and the resume that follows when its body broke and the download can resume (#457).
    private readonly struct DownloadAttempt
    {
        public DownloadAttempt(OpenUrzednikResult<RestDownload> result, DownloadResume? next)
        {
            Result = result;
            Next = next;
        }

        public OpenUrzednikResult<RestDownload> Result { get; }

        public DownloadResume? Next { get; }

        public static implicit operator DownloadAttempt(OpenUrzednikResult<RestDownload> result) => new(result, null);

        public static implicit operator DownloadAttempt(OpenUrzednikResult failure) => new(failure, null);
    }
}
