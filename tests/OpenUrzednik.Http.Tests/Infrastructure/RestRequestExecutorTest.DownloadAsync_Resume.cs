using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;

using Bogus;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.TestCommon.Extensions;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

// Resuming a broken download with Range and If-Range (#457). The bodies are 30 bytes unless a test says otherwise; the first 200 of a
// body breaks after 10 bytes, with the ministry host's validators (Last-Modified, a Date after it, no ETag; the probe of 29.12.2026).
public partial class RestRequestExecutorTest
{
    private const string ResumeBase = "https://files.example.com/flat/";
    private const string LastModifiedText = "Mon, 28 Dec 2026 21:19:59 GMT";
    private static readonly DateTimeOffset ResumeLastModified = new(2026, 12, 28, 21, 19, 59, TimeSpan.Zero);

    [Fact]
    public async Task DownloadAsync_Resume_206AfterABrokenBody_AppendsTheRestAndAsksWithRangeAndIfRange()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
        handler.Ranges.ShouldBe([null, "bytes=10-"]);
        handler.IfRanges.ShouldBe([null, LastModifiedText]);
        handler.Requests.ShouldAllBe(request => request.RequestUri == new Uri(ResumeBase + ArchivePath));
        handler.Requests[1].Headers.Accept.ShouldHaveSingleItem().MediaType.ShouldBe("*/*");
    }

    [Theory]
    [InlineData("\"v1\"", "\"v1\"")]
    [InlineData(null, LastModifiedText)]
    public async Task DownloadAsync_Resume_Validators_AsksWithTheStrongETagElseLastModified(string? eTag, string expectedIfRange)
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler,
            BrokenOk(body, 10, configure: response => response.Headers.ETag = eTag is null ? null : EntityTagHeaderValue.Parse(eTag)), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        handler.IfRanges.ShouldBe([null, expectedIfRange]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_StrongETagWithoutLastModified_Resumes()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10, configure: response =>
        {
            response.Content.Headers.LastModified = null;
            response.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
        }), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        destination.ToArray().ShouldBe(body);
        result.IsSuccess.ShouldBeTrue();
        handler.IfRanges.ShouldBe([null, "\"v1\""]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206AfterABrokenBody_StartsASpanPerRequestWithTheResendCount()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        var reset = new IOException("Connection reset");
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10, reset), Partial(body, 10));
        var (telemetry, logger, spans) = CreateResumeTelemetry(2);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        telemetry.TraceSource.ReceivedStartSpan(2, "test.http.get");
        spans[0].Received(1).SetTag("http.response.status_code", 200);
        spans[0].Received(1).RecordException(reset);
        spans[0].Received(1).SetTag("error.type", ConnectionFailedError.ErrorCode);
        spans[0].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Network failure");
        spans[0].DidNotReceive().SetTag("http.request.resend_count", Arg.Any<int>());
        spans[0].Received(1).Dispose();
        spans[1].Received(1).SetTag("http.request.resend_count", 1);
        spans[1].Received(1).SetTag("url.path", "/flat/plikplaski/20261120.7z");
        spans[1].Received(1).SetTag("http.response.status_code", 206);
        spans[1].DidNotReceive().SetStatus(Arg.Any<OpenUrzednikSpanStatus>(), Arg.Any<string?>());
        spans[1].DidNotReceive().SetTag("error.type", Arg.Any<string>());
        spans[1].Received(1).Dispose();
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ConnectionFailed, reset, "{provider} could not be reached for {path}", "provider", "test", "path", ArchivePath);
    }

    [Fact]
    public async Task DownloadAsync_Resume_TwoResumes_CountsTheResendsOnTheirSpans()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10), Partial(body, 10, delivered: 5, failure: new IOException("Connection reset")), Partial(body, 15));
        var (telemetry, _, spans) = CreateResumeTelemetry(3);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 2, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        spans[1].Received(1).SetTag("http.request.resend_count", 1);
        spans[2].Received(1).SetTag("http.request.resend_count", 2);
    }

    [Fact]
    public async Task DownloadAsync_Resume_SpanNotRecording_SetsNoResendCount()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10), Partial(body, 10));
        var (telemetry, _, spans) = CreateResumeTelemetry(2, recording: false);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        spans[1].DidNotReceive().SetTag("http.request.resend_count", Arg.Any<int>());
    }

    [Theory]
    [InlineData("memory")]
    [InlineData("position-keeping")]
    public async Task DownloadAsync_Resume_200ToTheResume_ReplacesTheBytesWrittenWithTheNewBody(string destinationKind)
    {
        // Arrange
        // The destination already holds 3 bytes of the caller's before the body; the new body is shorter than the bytes written, so a
        // destination that isn't truncated would keep the old bytes after it. The position-keeping destination moves only on a seek.
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        var changed = faker.Random.Bytes(12);
        byte[] prefix = [9, 9, 9];
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 20), new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(changed) });
        using var destination = destinationKind == "memory" ? new MemoryStream() : new PositionKeepingStream();
        foreach (var value in prefix)
            destination.WriteByte(value);

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(12);
        destination.ToArray().ShouldBe(prefix.Concat(changed).ToArray());
        handler.Ranges.ShouldBe([null, "bytes=20-"]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_200ToTheResumeBreaksToo_ResumesWithItsOwnValidator()
    {
        // Arrange
        // The new body's headers replace the first body's: its ETag, its length and the bytes it wrote.
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        var changed = faker.Random.Bytes(12);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 20),
            BrokenOk(changed, 5, configure: response => response.Headers.ETag = new EntityTagHeaderValue("\"v2\"")), Partial(changed, 5));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 2, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(12);
        destination.ToArray().ShouldBe(changed);
        handler.Ranges.ShouldBe([null, "bytes=20-", "bytes=5-"]);
        handler.IfRanges.ShouldBe([null, LastModifiedText, "\"v2\""]);
    }

    public static TheoryData<string, string> MismatchedRanges => new()
    {
        { "start", "bytes 11-29/30" },
        { "end", "bytes 10-28/30" },
        { "total", "bytes 10-29/31" },
        { "unit", "items 10-29/30" },
        { "absent", "none" },
        { "unsatisfied", "bytes */30" },
    };

    [Theory]
    [MemberData(nameof(MismatchedRanges))]
    public async Task DownloadAsync_Resume_206WithAnotherRange_ReturnsSerializationErrorAndWritesNothingOfIt(string mismatch, string actual)
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        var range = mismatch switch
        {
            "start" => new ContentRangeHeaderValue(11, 29, 30),
            "end" => new ContentRangeHeaderValue(10, 28, 30),
            "total" => new ContentRangeHeaderValue(10, 29, 31),
            "unit" => new ContentRangeHeaderValue(10, 29, 30) { Unit = "items" },
            "absent" => null,
            _ => new ContentRangeHeaderValue(30),
        };
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10),
            Partial(body, 10, configure: response => response.Content.Headers.ContentRange = range), Partial(body, 10));
        var (telemetry, logger, spans) = CreateResumeTelemetry(2);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
        error.Message.ShouldBe($"Test API response from plikplaski/20261120.7z has Content-Range {actual}, not bytes 10-29/30.");
        error.Exception.ShouldBeNull();
        destination.ToArray().ShouldBe(body.Take(10).ToArray());
        handler.Requests.Count.ShouldBe(2);
        spans[1].Received(1).SetTag("error.type", SerializationError.ErrorCode);
        spans[1].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Range mismatch");
        logger.Received(1).Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} isn't the rest of the body requested",
            "provider", "test", "path", ArchivePath);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206WithAnUpperCaseUnit_AppendsTheRest()
    {
        // Arrange: range units are case-insensitive (RFC 9110, 14.1)
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10),
            Partial(body, 10, configure: response => response.Content.Headers.ContentRange = new ContentRangeHeaderValue(10, 29, 30) { Unit = "BYTES" }));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        destination.ToArray().ShouldBe(body);
    }

    [Fact]
    public async Task DownloadAsync_Resume_BreaksOnceMoreThanAllowed_ReturnsTheLastConnectionFailedError()
    {
        // Arrange
        // Every 206 continues the body at the end of the bytes before it, with the first 200's validator; the fourth response, which
        // would complete the body, is never asked for.
        var body = new Faker().WithConstantSeed().Random.Bytes(40);
        var last = new IOException("Connection reset the third time");
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10, delivered: 10, failure: new IOException("Connection reset")),
            Partial(body, 20, delivered: 10, failure: last), Partial(body, 30));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 2, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeSameAs(last);
        handler.Ranges.ShouldBe([null, "bytes=10-", "bytes=20-"]);
        handler.IfRanges.ShouldBe([null, LastModifiedText, LastModifiedText]);
        destination.ToArray().ShouldBe(body.Take(30).ToArray());
    }

    [Fact]
    public async Task DownloadAsync_Resume_206BreaksToo_ResumesFromItsEnd()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(40);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10, delivered: 10, failure: new IOException("Connection reset")),
            Partial(body, 20, delivered: 10, failure: new IOException("Connection reset")), Partial(body, 30));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(40);
        destination.ToArray().ShouldBe(body);
        handler.Ranges.ShouldBe([null, "bytes=10-", "bytes=20-", "bytes=30-"]);
    }

    public static TheoryData<string> MissingResumeConditions => new()
    {
        "no-resumes", "no-content-length", "no-accept-ranges", "accept-ranges-none", "no-validator", "weak-etag", "no-date",
        "date-999ms", "nothing-written", "destination-not-seekable",
    };

    [Theory]
    [MemberData(nameof(MissingResumeConditions))]
    public async Task DownloadAsync_Resume_ConditionMissing_ReturnsTheConnectionFailedErrorAfterOneRequest(string missing)
    {
        // Arrange
        // The second response would complete the body: only the missing condition keeps the download from asking for it.
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        var reset = new IOException("Connection reset");
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, missing == "nothing-written" ? 0 : 10, reset, response => Remove(response, missing)), Partial(body, 10));
        using var destination = new GatedWriteStream(Task.CompletedTask);
        using var seekable = new MemoryStream();
        Stream target = missing == "destination-not-seekable" ? destination : seekable;

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider)
            .DownloadAsync(ArchivePath, target, 100, maxResumes: missing == "no-resumes" ? 0 : 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeSameAs(reset);
        handler.Requests.Count.ShouldBe(1);
    }

    // Removes the condition a resume needs from the first 200.
    private static void Remove(HttpResponseMessage response, string missing)
    {
        switch (missing)
        {
            case "no-content-length":
                response.Content.Headers.ContentLength = null;
                break;
            case "no-accept-ranges":
                response.Headers.AcceptRanges.Clear();
                break;
            case "accept-ranges-none":
                response.Headers.AcceptRanges.Clear();
                response.Headers.AcceptRanges.Add("none");
                break;
            case "no-validator":
                response.Content.Headers.LastModified = null;
                break;
            case "weak-etag":
                // With Last-Modified: a client with an entity tag may not send a date in If-Range (RFC 9110, 13.1.5).
                response.Headers.ETag = new EntityTagHeaderValue("\"v1\"", isWeak: true);
                break;
            case "no-date":
                response.Headers.Date = null;
                break;
            case "date-999ms":
                response.Headers.Date = ResumeLastModified.AddMilliseconds(999);
                break;
        }
    }

    [Fact]
    public async Task DownloadAsync_Resume_DateOneSecondAfterLastModified_Resumes()
    {
        // Arrange: RFC 9110, 13.1.5: a Last-Modified at least one second before the Date is a strong validator
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10, configure: response => response.Headers.Date = ResumeLastModified.AddSeconds(1)), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        handler.Requests.Count.ShouldBe(2);
    }

    public static TheoryData<string> FailuresThatDontResume => new() { "decoding", "rejected" };

    [Theory]
    [MemberData(nameof(FailuresThatDontResume))]
    public async Task DownloadAsync_Resume_BodyFailsOtherThanByABrokenConnection_ReturnsItsErrorAfterOneRequest(string failure)
    {
        // Arrange: a body that can't be decompressed, or a resilience handler's rejection, isn't a broken connection
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        Exception thrown = failure == "decoding" ? new InvalidDataException("Corrupt data.") : ResilienceRejection.Create("Circuit open", new InvalidOperationException("open"));
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10, thrown), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem();
        error.ShouldBeOfType(failure == "decoding" ? typeof(SerializationError) : typeof(ServiceUnavailableError));
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task DownloadAsync_Resume_BodyShorterThanItsContentLength_ResumesFromItsEnd()
    {
        // Arrange: the body ends after 10 of its 30 bytes, as a connection closed early does
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, ShortOk(body, 10), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
        handler.Ranges.ShouldBe([null, "bytes=10-"]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206ShorterThanItsContentLength_ResumesAgainFromItsEnd()
    {
        // Arrange: the 206 declares the 20 bytes it continues with, and ends after 5 of them
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10, delivered: 5), Partial(body, 15));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 2, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
        handler.Ranges.ShouldBe([null, "bytes=10-", "bytes=15-"]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206ShorterThanItsContentLengthWithNoResumeLeft_ReturnsConnectionFailedErrorCountingFromItsStart()
    {
        // Arrange: the 206 starts at byte 10 of 30, declares the 20 bytes it continues with, and ends after 5 of them
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10, delivered: 5));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the message counts the bytes of the 206 alone, not the position it started at
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>();
        error.Message.ShouldBe("Test API could not be reached for plikplaski/20261120.7z: The response ended after 5 of 20 bytes.");
        handler.Ranges.ShouldBe([null, "bytes=10-"]);
        destination.ToArray().ShouldBe(body.Take(15).ToArray());
    }

    [Fact]
    public async Task DownloadAsync_Resume_ResumeAnsweredWithAnErrorStatus_ReturnsItsError()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpServiceUnavailableError>();
        handler.Requests.Count.ShouldBe(2);
        destination.ToArray().ShouldBe(body.Take(10).ToArray());
    }

    [Fact]
    public async Task DownloadAsync_Resume_ResumeCannotConnect_ReturnsItsConnectionFailedError()
    {
        // Arrange: the resume's own send fails; a failure before any body is no broken body, so it doesn't resume again
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), null, Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeOfType<HttpRequestException>().Message.ShouldBe("Connection refused");
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task DownloadAsync_Resume_DeadlineElapsesDuringTheFirstBody_ReturnsRequestTimeoutErrorWithoutResuming()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, Ok(body, 10, async cancellationToken =>
        {
            _timeProvider.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        }), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMilliseconds(100))
            .DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromMilliseconds(100));
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The lambda's task completes before the using ends: the test awaits the download first.")]
    public async Task DownloadAsync_Resume_DeadlineElapsesDuringTheResume_ReturnsRequestTimeoutErrorOfTheOneDeadline()
    {
        // Arrange
        // 60 ms go by in each request: only together do they pass the 100 ms deadline, which covers every request of the download.
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler,
            Ok(body, 10, _ =>
            {
                _timeProvider.Advance(TimeSpan.FromMilliseconds(60));
                return Task.FromException<int>(new IOException("Connection reset"));
            }),
            Partial(body, 10, delivered: 5, next: async cancellationToken =>
            {
                _timeProvider.Advance(TimeSpan.FromMilliseconds(60));
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
                return 0;
            }),
            Partial(body, 15));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMilliseconds(100))
            .DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromMilliseconds(100));
        handler.Requests.Count.ShouldBe(2);
        destination.ToArray().ShouldBe(body.Take(15).ToArray());
    }

    [Fact]
    public async Task DownloadAsync_Resume_CallerCancelsDuringTheResume_ThrowsOperationCanceledExceptionAndMarksOnlyTheResumeOther()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var cts = new CancellationTokenSource();
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10), Partial(body, 10, delivered: 5, next: async cancellationToken =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        }));
        var (telemetry, _, spans) = CreateResumeTelemetry(2);
        using var destination = new MemoryStream();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => CreateConnection(httpClient, telemetry, _timeProvider, TimeSpan.FromMinutes(5))
            .DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: cts.Token));

        // Assert
        spans[0].Received(1).SetTag("error.type", ConnectionFailedError.ErrorCode);
        spans[0].DidNotReceive().SetTag("error.type", "_OTHER");
        spans[1].Received(1).SetTag("error.type", "_OTHER");
        spans[1].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Unexpected exception");
        spans[1].Received(1).Dispose();
    }

    [Fact]
    public async Task DownloadAsync_Resume_206RunsPastItsContentRange_ReturnsSerializationErrorWithoutTheReadPastIt()
    {
        // Arrange
        // The 206 sends 25 bytes where its Content-Range, bytes 10-29/30, has 20; the limit of 100 is far off.
        var longer = new Faker().WithConstantSeed().Random.Bytes(35);
        var body = longer.Take(30).ToArray();
        var (provider, logger, spans) = CreateResumeTelemetry(2);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10),
            Partial(longer, 10, configure: response => response.Content.Headers.ContentRange = new ContentRangeHeaderValue(10, 29, 30)));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, provider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().Message
            .ShouldBe("Test API response from plikplaski/20261120.7z runs past its Content-Range bytes 10-29/30.");
        destination.ToArray().ShouldBe(body.Take(10).ToArray());
        handler.Requests.Count.ShouldBe(2);
        spans[1].Received(1).SetTag("error.type", SerializationError.ErrorCode);
        spans[1].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Range mismatch");
        logger.Received(1).Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} isn't the rest of the body requested",
            "provider", "test", "path", ArchivePath);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206WithoutContentLengthEndsEarly_ResumesAgainFromItsEnd()
    {
        // Arrange: the 206 has no Content-Length, so only its Content-Range says that 15 of its 20 bytes are missing
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10),
            Partial(body, 10, delivered: 5, configure: response => response.Content.Headers.ContentLength = null), Partial(body, 15));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 2, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
        handler.Ranges.ShouldBe([null, "bytes=10-", "bytes=15-"]);
    }

    [Fact]
    public async Task DownloadAsync_Resume_200BreaksAfterAllItsBytes_ReturnsTheConnectionFailedErrorAfterOneRequest()
    {
        // Arrange: all 30 bytes arrived before the reset, so a resume would ask for bytes=30-, past the end
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        var reset = new IOException("Connection reset");
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 30, reset), Partial(body, 10));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeSameAs(reset);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task DownloadAsync_Resume_206BreaksAfterAllItsBytes_ReturnsTheConnectionFailedErrorAfterTwoRequests()
    {
        // Arrange: the 206 delivered the 20 bytes left before the reset; a resume would get the 416 of a range past the end
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        var reset = new IOException("Connection reset");
        using var httpClient = CreateResumeClient(out var handler, BrokenOk(body, 10), Partial(body, 10, failure: reset),
            new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 3, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeSameAs(reset);
        destination.ToArray().ShouldBe(body);
        handler.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task DownloadAsync_Resume_200ToTheResumeOverTheLimit_ReturnsSerializationError()
    {
        // Arrange: the changed body's own Content-Length is checked as the first one was
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        using var httpClient = CreateResumeClient(out _, BrokenOk(body, 10), new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(faker.Random.Bytes(31)) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 30, maxResumes: 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().Message.ShouldBe("Test API response from plikplaski/20261120.7z exceeds the limit of 30 bytes.");
        destination.Length.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_Resume_NegativeMaxResumes_ThrowsArgumentOutOfRangeExceptionAndSendsNothing(bool displayPath)
    {
        // Arrange
        using var httpClient = CreateResumeClient(out var handler, new HttpResponseMessage(HttpStatusCode.OK));
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await Should.ThrowAsync<ArgumentOutOfRangeException>(() => displayPath
            ? sut.DownloadAsync(ArchivePath, ArchivePath, destination, 10, maxResumes: -1, cancellationToken: TestContext.Current.CancellationToken)
            : sut.DownloadAsync(ArchivePath, destination, 10, maxResumes: -1, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        exception.ParamName.ShouldBe("maxResumes");
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task DownloadAsync_Resume_ZeroMaxResumes_CopiesACompleteBody()
    {
        // Arrange
        var body = new Faker().WithConstantSeed().Random.Bytes(30);
        using var httpClient = CreateResumeClient(out _, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, maxResumes: 0, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
    }

    private static HttpClient CreateResumeClient(out SentRequests requests, params HttpResponseMessage?[] responses)
    {
        requests = new SentRequests();
        return new HttpClient(new SequenceHttpMessageHandler(requests, responses)) { BaseAddress = new Uri(ResumeBase) };
    }

    // Telemetry whose trace source returns `count` spans in turn.
    private static (ClientTelemetry Provider, IOpenUrzednikLogger Logger, IOpenUrzednikSpan[] Spans) CreateResumeTelemetry(int count, bool recording = true)
    {
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var spans = Enumerable.Range(0, count).Select(_ => Substitute.For<IOpenUrzednikSpan>()).ToArray();
        foreach (var span in spans)
            span.IsRecording.Returns(recording);
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpans(spans[0], spans.Skip(1).ToArray());
        return (new ClientTelemetry(logger, tracer), logger, spans);
    }

    // A 200 of the whole body that a resume can continue: Content-Length, Accept-Ranges: bytes, and Last-Modified 10 hours before its
    // Date. It delivers the first `delivered` bytes, then lets `next` decide each later read.
    // `configure` changes the response's headers before it is sent.
    private static HttpResponseMessage Ok(byte[] body, int delivered, Func<CancellationToken, Task<int>> next, Action<HttpResponseMessage>? configure = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ScriptedContent(body.Take(delivered).ToArray(), body.Length, next) };
        response.Content.Headers.LastModified = ResumeLastModified;
        response.Headers.Date = ResumeLastModified.AddHours(10);
        response.Headers.AcceptRanges.Add("bytes");
        configure?.Invoke(response);
        return response;
    }

    // The 200 of Ok whose connection breaks after `delivered` bytes (a reset by default).
    private static HttpResponseMessage BrokenOk(byte[] body, int delivered, Exception? failure = null, Action<HttpResponseMessage>? configure = null)
        => Ok(body, delivered, _ => Task.FromException<int>(failure ?? new IOException("Connection reset")), configure);

    // The 200 of Ok whose body ends after `delivered` bytes.
    private static HttpResponseMessage ShortOk(byte[] body, int delivered)
        => Ok(body, delivered, _ => Task.FromResult(0));

    // A 206 with the rest of the body from `from`: Content-Range `bytes {from}-{end}/{length}` and the Content-Length of the rest. It
    // delivers `delivered` bytes (all of the rest by default), then fails with `failure`, or ends when there is none.
    private static HttpResponseMessage Partial(byte[] body, int from, int? delivered = null, Exception? failure = null, Action<HttpResponseMessage>? configure = null)
        => Partial(body, from, delivered, failure is null ? _ => Task.FromResult(0) : _ => Task.FromException<int>(failure), configure);

    private static HttpResponseMessage Partial(byte[] body, int from, int? delivered, Func<CancellationToken, Task<int>> next, Action<HttpResponseMessage>? configure = null)
    {
        var rest = body.Skip(from).ToArray();
        var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new ScriptedContent(rest.Take(delivered ?? rest.Length).ToArray(), rest.Length, next),
        };
        response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, body.Length - 1, body.Length);
        response.Content.Headers.LastModified = ResumeLastModified;
        configure?.Invoke(response);
        return response;
    }

    // A body of `declaredLength` bytes (Content-Length) that delivers `first` in one read, unless it is empty, then lets `next` decide
    // each later read.
    private sealed class ScriptedContent(byte[] first, long declaredLength, Func<CancellationToken, Task<int>> next) : HttpContent
    {
        protected override Task<Stream> CreateContentReadStreamAsync()
        {
#pragma warning disable CA2000 // HttpContent owns the stream it gets from here and disposes it with the content
            return Task.FromResult<Stream>(new ScriptedStream(first, next));
#pragma warning restore CA2000
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            length = declaredLength;
            return true;
        }
    }

    private sealed class ScriptedStream(byte[] first, Func<CancellationToken, Task<int>> next) : AsyncReadStream
    {
        private bool _delivered = first.Length == 0;

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (_delivered)
                return next(cancellationToken);

            _delivered = true;
            Array.Copy(first, 0, buffer, offset, first.Length);
            return Task.FromResult(first.Length);
        }
    }
}
