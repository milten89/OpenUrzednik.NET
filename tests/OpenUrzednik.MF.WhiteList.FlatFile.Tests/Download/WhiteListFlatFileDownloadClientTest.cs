using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// Shared helpers; tests are in one file per method. The archives are the 7z fixtures of the ministry's test day (ArchiveFixtures), and
// every client works in its own temporary directory, so a test sees exactly the files its call left behind.
public sealed partial class WhiteListFlatFileDownloadClientTest : IDisposable
{
    // The template of ArchiveLayoutAccepted (2012, #576).
    private const string LayoutAcceptedTemplate = "MF White List flat file of {date} accepted by {operation} in another archive layout: {refusal}";

    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixtures' day, and midnight is 12 hours away.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    // BinaryFileAsync's file, once it has decoded it.
    private static byte[]? CachedBinaryFile;

    private readonly TempDirectory _directory = new();
    private readonly List<HttpClient> _httpClients = [];

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _directory.Dispose();
    }

    private WhiteListFlatFileDownloadClient CreateSut(HttpMessageHandler handler, IOpenUrzednikLogger? logger = null,
        IOpenUrzednikTraceSource? traceSource = null, IOpenUrzednikMetrics? metrics = null, long maxArchiveLength = FlatFileLimits.MaxArchiveLength, long? maxBinaryLength = null)
    {
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now),
            new OpenUrzednikTelemetry { Logger = logger, TraceSource = traceSource, Metrics = metrics })
        {
            MaxArchiveLength = maxArchiveLength,
            MaxBinaryLength = maxBinaryLength ?? FlatFileLimits.MaxBinaryLength,
        };
    }

    private WhiteListFlatFileDownloadClient CreateSut(HttpResponseMessage response, out SentRequest handler, IOpenUrzednikLogger? logger = null,
        IOpenUrzednikTraceSource? traceSource = null, IOpenUrzednikMetrics? metrics = null, long maxArchiveLength = FlatFileLimits.MaxArchiveLength, long? maxBinaryLength = null)
    {
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        return CreateSut(stub, logger, traceSource, metrics, maxArchiveLength, maxBinaryLength);
    }

    // A client for the methods that send no request.
    private WhiteListFlatFileDownloadClient CreateSut(IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? traceSource = null,
        IOpenUrzednikMetrics? metrics = null, long maxArchiveLength = FlatFileLimits.MaxArchiveLength, long? maxBinaryLength = null)
        => CreateSut(new HttpResponseMessage(HttpStatusCode.NotImplemented), out _, logger, traceSource, metrics, maxArchiveLength, maxBinaryLength);

    // A client that runs `afterDecoding` on the working file an archive was decoded into, before the client checks that file, and
    // wraps the work files it opens with `wrapWorkFile`, if given.
    private WhiteListFlatFileDownloadClient CreateSut(HttpResponseMessage response, Action<string> afterDecoding, Func<Stream, Stream>? wrapWorkFile = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(response));
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            AfterDecoding = afterDecoding,
            WrapWorkFile = wrapWorkFile ?? (static stream => stream),
        };
    }

    // A client that creates its work files with `createWorkFile` (the path, the options besides asynchronous I/O).
    private WhiteListFlatFileDownloadClient CreateSut(Func<string, FileOptions, FileStream> createWorkFile)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            CreateWorkFileStream = createWorkFile,
        };
    }

    // A client of the given option that serves the response, if given.
    private WhiteListFlatFileDownloadClient CreateLayoutSut(bool acceptOtherArchiveLayouts, IOpenUrzednikLogger logger, IOpenUrzednikTraceSource traceSource,
        HttpResponseMessage? response = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(response ?? new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        var options = new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath, AcceptOtherArchiveLayouts = acceptOtherArchiveLayouts };
        return new WhiteListFlatFileDownloadClient(httpClient, options, new FakeTimeProvider(Now),
            new OpenUrzednikTelemetry { Logger = logger, TraceSource = traceSource });
    }

    // Flips the first byte of the active list of a written day file: the checksum no longer matches.
    private static void Damage(string path)
    {
        var bytes = File.ReadAllBytes(path);
        bytes[BinaryDayFormat.HeaderLength] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
    }

    private static HttpResponseMessage Archive(string fixture)
        => new(HttpStatusCode.OK) { Content = new ByteArrayContent(ArchiveFixtures.Bytes(fixture)) };

    // The binary day file of the fixtures' day, as the client keeps it: a copy the caller may change. The fixtures' archive is decoded
    // once per test run, since many tests start from the file and a mutation run repeats them for each mutant (#553).
    private static async Task<byte[]> BinaryFileAsync()
    {
        var binaryFile = Volatile.Read(ref CachedBinaryFile);
        if (binaryFile is null)
        {
            using var directory = new TempDirectory();
            var path = directory.File("day.bin");
            using (var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z")))
                (await ArchiveDecoder.DecodeAsync(archive, path, ArchiveFixtures.Day, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            binaryFile = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            Volatile.Write(ref CachedBinaryFile, binaryFile);
        }

        return (byte[])binaryFile.Clone();
    }

    // The day is the fixtures' day, and its working file is the only file in the work directory.
    private void ShouldBeTheTestDay(OpenUrzednikResult<WhiteListFlatFileDay> result)
    {
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.Message)));
        var day = result.Value;
        day.Date.ShouldBe(Day);
        day.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        day.ExemptCount.ShouldBe(ArchiveFixtures.ExemptCount);
        day.TransformationCount.ShouldBe(5000);
        day.Masks.ShouldBe([ArchiveFixtures.Mask]);
        var file = _directory.Files().ShouldHaveSingleItem();
        Path.GetFileName(file).ShouldMatch("^20191121-[0-9a-f]{32}\\.bin$");
        new FileInfo(file).Length.ShouldBe(new BinaryDayLayout(ArchiveFixtures.ActiveCount, ArchiveFixtures.ExemptCount, 1).FileLength);
    }

    // The call failed with one error of the given type and left nothing in the work directory.
    private TError ShouldFailWith<TError>(OpenUrzednikResult<WhiteListFlatFileDay> result)
    {
        result.IsFailure.ShouldBeTrue();
        _directory.Files().ShouldBeEmpty();
        return result.Errors.ShouldHaveSingleItem().ShouldBeOfType<TError>();
    }

    private static (IOpenUrzednikLogger Logger, IOpenUrzednikSpan Span, IOpenUrzednikSpan HttpSpan, IOpenUrzednikTraceSource Tracer) CreateTelemetrySubstitutes()
    {
        var logger = Substitute.For<IOpenUrzednikLogger>();
        logger.IsEnabled(Arg.Any<OpenUrzednikLogLevel>()).Returns(true);
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(true);
        var httpSpan = Substitute.For<IOpenUrzednikSpan>();
        httpSpan.IsRecording.Returns(true);
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(span);
        tracer.ReturnsSpan("mf_white_list_flat_file.http.get", httpSpan);
        return (logger, span, httpSpan, tracer);
    }

    /// <summary>A readable stream over bytes that cancels a token when it reaches its end.</summary>
    private sealed class CancellingStream(byte[] bytes, CancellationTokenSource source) : MemoryStream(bytes)
    {
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            var read = Read(buffer, offset, count);
            if (read == 0)
                await source.CancelAsync();
            return read;
        }

#if NET
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = Read(buffer.Span);
            if (read == 0)
                await source.CancelAsync();
            return read;
        }
#endif
    }

    /// <summary>A readable stream whose reads fail, like a broken store.</summary>
    private sealed class FailingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The store broke.");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that can't be read.</summary>
    private sealed class WriteOnlyStream : MemoryStream
    {
        public override bool CanRead => false;
    }
}
