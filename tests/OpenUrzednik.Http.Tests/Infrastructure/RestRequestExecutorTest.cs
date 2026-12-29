using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using Bogus;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

// Shared fields and helpers; tests are in one file per method.
public partial class RestRequestExecutorTest
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };
    private static readonly JsonTypeInfo<TestDto> TypeInfo = (JsonTypeInfo<TestDto>)JsonOptions.GetTypeInfo(typeof(TestDto));

    private readonly FakeTimeProvider _timeProvider = new();
    private readonly ClientTelemetry _telemetryProvider = new(NullOpenUrzednikLogger.Instance, NullOpenUrzednikTraceSource.Instance);

    private static readonly RestProviderProfile Profile = new("test", "Test API");

    // Providers resolve the base address themselves; the tests take it from the HttpClient.
    private static RestRequestExecutor CreateConnection(HttpClient httpClient, ClientTelemetry telemetryProvider, TimeProvider timeProvider, TimeSpan? timeout = null)
        => new(httpClient, httpClient?.BaseAddress ?? new Uri("https://api.example.com/"), Profile, timeout, telemetryProvider, timeProvider);

    private static HttpClient CreateHttpClient(Faker faker, HttpResponseMessage response)
        => CreateHttpClient(faker, response, out _);

    private static HttpClient CreateHttpClient(Faker faker, HttpResponseMessage response, out SentRequest handler)
    {
        var baseAddress = faker.Internet.UrlWithPath("https").TrimEnd('/') + '/';
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        return new HttpClient(stub) { BaseAddress = new Uri(baseAddress) };
    }

    // Returns the exception the call throws itself, before a task exists (#452). A call that returns a task, even a faulted one,
    // fails the test once that task has finished, so the task never runs on against a stream the test has disposed.
    private static async Task<TException> ShouldThrowFromTheCallAsync<TException>(Func<Task> call)
        where TException : Exception
    {
        Task? returned = null;
        try
        {
            return Should.Throw<TException>(() => { returned = call(); });
        }
        finally
        {
            if (returned is not null)
                await Task.WhenAny(returned);
        }
    }

    // Checks that the call returns a task that is already cancelled, and throws nothing itself: for a token cancelled before the
    // call (#452). Like ShouldThrowFromTheCallAsync, it waits for a task the call returned before the test disposes anything.
    private static async Task ShouldReturnACancelledTaskFromTheCallAsync(Func<Task> call)
    {
        Task? returned = null;
        try
        {
            Should.NotThrow(() => { returned = call(); });
            returned.ShouldNotBeNull().IsCanceled.ShouldBeTrue();
        }
        finally
        {
            if (returned is not null)
                await Task.WhenAny(returned);
        }
    }

    // Calls the GetAsync overload with a display path, or the one without: for the checks both overloads make.
    private static Task<OpenUrzednikResult<TDto>> CallGetAsync<TDto>(RestRequestExecutor sut, string relativePath, bool displayPath, JsonTypeInfo<TDto> typeInfo)
        => displayPath
            ? sut.GetAsync(relativePath, DisplayPath, typeInfo, TestContext.Current.CancellationToken)
            : sut.GetAsync(relativePath, typeInfo, TestContext.Current.CancellationToken);

    // Calls the DownloadAsync overload with a display path, or the one without: for the checks both overloads make.
    private static Task<OpenUrzednikResult<RestDownload>> CallDownloadAsync(RestRequestExecutor sut, string relativePath, bool displayPath, Stream destination, long maxLength, int maxResumes = 0)
        => displayPath
            ? sut.DownloadAsync(relativePath, DisplayPath, destination, maxLength, maxResumes, TestContext.Current.CancellationToken)
            : sut.DownloadAsync(relativePath, destination, maxLength, maxResumes, TestContext.Current.CancellationToken);

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, TestDto dto)
        => new(statusCode) { Content = JsonContent.Create(dto, TypeInfo) };

    private static (ClientTelemetry Provider, IOpenUrzednikLogger Logger, IOpenUrzednikSpan Span) CreateTelemetrySubstitutes()
    {
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var span = Substitute.For<IOpenUrzednikSpan>();
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(span);
        return (new ClientTelemetry(logger, tracer), logger, span);
    }

    private sealed record TestDto(string Name, int Value);

    // A response body that never finishes arriving: reads complete only when they are cancelled.
#if !NET
    // Like NeverEndingStream, but its reads ignore the token, as .NET Framework's response stream does once a read has started.
    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class TokenIgnoringStream(Action onRead) : Stream
    {
        private readonly TaskCompletionSource<int> _never = new();

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            onRead();
            return _never.Task;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
#endif

    // onRead runs at the start of each read, e.g. to move a FakeTimeProvider past the request deadline while the read waits.
    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class NeverEndingStream(Action? onRead = null) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

#if NET
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            onRead?.Invoke();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
#else
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            onRead?.Invoke();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        }
#endif

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // A readable, non-seekable response body; subclasses implement the asynchronous read.
    private abstract class AsyncReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // A response body that arrives only once the gate opens.
    private sealed class GatedStream(Task gate, byte[] body) : AsyncReadStream
    {
        private int _position;

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            await gate.ConfigureAwait(false);
            var read = Math.Min(count, body.Length - _position);
            Array.Copy(body, _position, buffer, offset, read);
            _position += read;
            return read;
        }
    }

    // A response body whose reads fail, as .NET's response stream does when the connection breaks while the body streams.
    private sealed class FailingStream(Exception exception) : AsyncReadStream
    {
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => Task.FromException<int>(exception);
    }

    // A response body that opens its stream only once the gate opens.
    private sealed class GatedContent(Task gate, byte[] body) : HttpContent
    {
        protected override async Task<Stream> CreateContentReadStreamAsync()
        {
            await gate.ConfigureAwait(false);
            return new MemoryStream(body);
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(body, 0, body.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = body.Length;
            return true;
        }
    }

    // A response body that delivers its first bytes, then lets the next read decide (wait until cancelled, fail).
    private sealed class PartialStream(byte[] first, Func<CancellationToken, Task<int>> next) : AsyncReadStream
    {
        private bool _delivered;

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_delivered)
                return next(cancellationToken);

            _delivered = true;
            Array.Copy(first, 0, buffer, offset, first.Length);
            return Task.FromResult(first.Length);
        }
    }

    // A response body without a length that delivers at most chunkSize bytes per read, as a network stream does.
    private sealed class ChunkedStream(byte[] body, int chunkSize) : AsyncReadStream
    {
        private int _position;

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var read = Math.Min(Math.Min(count, chunkSize), body.Length - _position);
            Array.Copy(body, _position, buffer, offset, read);
            _position += read;
            return Task.FromResult(read);
        }
    }

    // A download destination whose writes fail, e.g. a full disk.
    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class FailingWriteStream(Exception exception) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => Task.FromException(exception);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    // A download destination that accepts each write only once the gate opens.
    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class GatedWriteStream(Task gate) : Stream
    {
        private readonly MemoryStream _written = new();

        public byte[] Written => _written.ToArray();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            await gate.ConfigureAwait(false);
            _written.Write(buffer, offset, count);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _written.Dispose();
            base.Dispose(disposing);
        }
    }

    // A slow download destination: each write takes delay on the client's clock, then honours its token (a write it cancelled
    // throws OperationCanceledException).
    [SuppressMessage("Performance", "CA1844:Provide memory-based overrides of async methods when subclassing 'Stream'", Justification = "A test stream: the memory-based methods of Stream forward to this array-based override.")]
    private sealed class SlowWriteStream(FakeTimeProvider clock, TimeSpan delay) : Stream
    {
        private readonly MemoryStream _written = new();

        public byte[] Written => _written.ToArray();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            // The write takes delay on the client's clock.
            clock.Advance(delay);
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled(cancellationToken);

            _written.Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _written.Dispose();
            base.Dispose(disposing);
        }
    }

    // A response body whose stream can't be opened: the failure comes from opening it, unwrapped (buffered content would wrap an
    // IOException in an HttpRequestException on .NET).
    private sealed class FailingOpenContent(Exception exception) : HttpContent
    {
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromException<Stream>(exception);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(exception);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    // A download destination whose SetLength leaves the position where it was, as the Stream contract allows: only a seek moves it.
    private sealed class PositionKeepingStream : MemoryStream
    {
        public override void SetLength(long value)
        {
            var position = Position;
            base.SetLength(value);
            Position = position;
        }
    }

    // The requests a SequenceHttpMessageHandler was sent, with their Range and If-Range headers. Not disposable: the HttpClient owns the
    // handler, so a test helper hands this out rather than the handler itself.
    private sealed class SentRequests
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public IReadOnlyList<string?> Ranges => Requests.Select(request => request.Headers.Range?.ToString()).ToList();

        public IReadOnlyList<string?> IfRanges => Requests.Select(request => request.Headers.IfRange?.ToString()).ToList();
    }

    // Answers each request with the next response, in order (the last one again after them), or a null one by refusing the
    // connection (HttpRequestException); it owns the responses, and records each request in `sent`.
    private sealed class SequenceHttpMessageHandler(SentRequests sent, params HttpResponseMessage?[] responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            sent.Requests.Add(request);
            var response = responses[Math.Min(sent.Requests.Count, responses.Length) - 1];
            return response is null
                ? Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused"))
                : Task.FromResult(response);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var response in responses)
                    response?.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // Answers once the gate opens.
    private sealed class GatedHttpMessageHandler(Task gate, HttpResponseMessage response) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await gate.ConfigureAwait(false);
            return response;
        }
    }

    private sealed class DisposeTrackingContent(string body) : StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private static RestRequestExecutor CreateConnectionWithOverride(HttpClient httpClient, Func<ErrorResponseContext, Task<OpenUrzednikError?>> mapErrorAsync, ClientTelemetry? telemetry = null)
        => new(httpClient, httpClient.BaseAddress!, new RestProviderProfile("test", "Test API", mapErrorAsync), telemetry: telemetry);
}
