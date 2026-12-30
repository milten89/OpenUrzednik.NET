using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;

using Bogus;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Infrastructure;

public partial class RestRequestExecutorTest
{
    private const string ArchivePath = "plikplaski/20261120.7z";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_NullRelativePath_ThrowsArgumentNullExceptionFromTheCall(bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await ShouldThrowFromTheCallAsync<ArgumentNullException>(() => CallDownloadAsync(sut, null!, displayPath, destination, 10));

        // Assert
        exception.ParamName.ShouldBe("relativePath");
        handler.Request.ShouldBeNull();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("", true)]
    [InlineData("   ", false)]
    [InlineData("   ", true)]
    public async Task DownloadAsync_EmptyOrWhiteSpaceRelativePath_ThrowsArgumentExceptionFromTheCall(string relativePath, bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await ShouldThrowFromTheCallAsync<ArgumentException>(() => CallDownloadAsync(sut, relativePath, displayPath, destination, 10));

        // Assert
        exception.ParamName.ShouldBe("relativePath");
        handler.Request.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_NullDestination_ThrowsArgumentNullExceptionFromTheCall(bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await ShouldThrowFromTheCallAsync<ArgumentNullException>(() => CallDownloadAsync(sut, ArchivePath, displayPath, null!, 10));

        // Assert
        exception.ParamName.ShouldBe("destination");
        handler.Request.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_ReadOnlyDestination_ThrowsArgumentExceptionFromTheCallAndSendsNothing(bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var destination = new MemoryStream([], writable: false);
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await ShouldThrowFromTheCallAsync<ArgumentException>(() => CallDownloadAsync(sut, ArchivePath, displayPath, destination, 10));

        // Assert
        exception.ParamName.ShouldBe("destination");
        handler.Request.ShouldBeNull();
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    public async Task DownloadAsync_NonPositiveMaxLength_ThrowsArgumentOutOfRangeExceptionFromTheCall(long maxLength, bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act
        var exception = await ShouldThrowFromTheCallAsync<ArgumentOutOfRangeException>(() => CallDownloadAsync(sut, ArchivePath, displayPath, destination, maxLength));

        // Assert
        exception.ParamName.ShouldBe("maxLength");
        handler.Request.ShouldBeNull();
    }

    [Fact]
    public async Task DownloadAsync_MaxLengthOfOneByte_CopiesAOneByteBody()
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([7]) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 1, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(1);
        destination.ToArray().ShouldBe([7]);
    }

    [Fact]
    public async Task DownloadAsync_NullDisplayPath_ThrowsArgumentNullExceptionFromTheCall()
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK))) { BaseAddress = new Uri(DisplayBaseAddress) };
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act && Assert
        (await ShouldThrowFromTheCallAsync<ArgumentNullException>(() => sut.DownloadAsync(IdentifierPath, null!, destination, 10, cancellationToken: TestContext.Current.CancellationToken)))
            .ParamName.ShouldBe("displayPath");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task DownloadAsync_EmptyOrWhiteSpaceDisplayPath_ThrowsArgumentExceptionFromTheCall(string displayPath)
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK))) { BaseAddress = new Uri(DisplayBaseAddress) };
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);

        // Act && Assert
        (await ShouldThrowFromTheCallAsync<ArgumentException>(() => sut.DownloadAsync(IdentifierPath, displayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken)))
            .ParamName.ShouldBe("displayPath");
    }

    // Unlike an invalid argument, a token cancelled before the call cancels the returned task, as the task-based asynchronous
    // pattern asks (#452).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadAsync_AlreadyCancelledToken_ReturnsACancelledTaskWithoutThrowingFromTheCall(bool displayPath)
    {
        // Arrange
        using var httpClient = CreateHttpClient(new Faker().WithConstantSeed(), new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        using var destination = new MemoryStream();
        var sut = CreateConnection(httpClient, _telemetryProvider, _timeProvider);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act && Assert
        await ShouldReturnACancelledTaskFromTheCallAsync(() => displayPath
            ? sut.DownloadAsync(ArchivePath, DisplayPath, destination, 10, cancellationToken: cts.Token)
            : sut.DownloadAsync(ArchivePath, destination, 10, cancellationToken: cts.Token));
        handler.Request.ShouldBeNull();
        destination.Length.ShouldBe(0);
    }

    [Fact]
    public async Task DownloadAsync_AlreadyCancelledToken_SendsNothingAndStartsNoSpan()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK), out var handler);
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        using var destination = new MemoryStream();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => CreateConnection(httpClient, new ClientTelemetry(traceSource: tracer), _timeProvider)
            .DownloadAsync(ArchivePath, destination, 10, cancellationToken: cts.Token));

        // Assert
        handler.Request.ShouldBeNull();
        tracer.DidNotReceiveStartSpan();
    }

    [Fact]
    public async Task DownloadAsync_ValidRequest_CopiesTheBodyAndReturnsItsLengthAndValidators()
    {
        // Arrange
        // Larger than the copy buffer and delivered in parts, as a network stream does, so the copy takes several reads.
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(200_000);
        var lastModified = new DateTimeOffset(2026, 11, 19, 21, 10, 0, TimeSpan.Zero);
        using var bodyStream = new ChunkedStream(body, 65_536);
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(bodyStream) };
        response.Headers.ETag = new EntityTagHeaderValue("\"20261120\"");
        response.Headers.AcceptRanges.Add("bytes");
        response.Content.Headers.LastModified = lastModified;
        using var httpClient = CreateHttpClient(faker, response, out var handler);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, body.Length, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().Headers.Accept.ShouldHaveSingleItem().MediaType.ShouldBe("*/*");
        var download = result.Value;
        download.Length.ShouldBe(body.Length);
        download.ETag.ShouldBe("\"20261120\"");
        download.LastModified.ShouldBe(lastModified);
        download.AcceptsRanges.ShouldBeTrue();
        destination.ToArray().ShouldBe(body);
    }

    [Fact]
    public async Task DownloadAsync_ResponseWithoutValidators_ReturnsNoETagNoLastModifiedAndNoRanges()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var download = result.Value;
        download.Length.ShouldBe(3);
        download.ETag.ShouldBeNull();
        download.LastModified.ShouldBeNull();
        download.AcceptsRanges.ShouldBeFalse();
    }

    [Theory]
    [InlineData("bytes", true)]
    [InlineData("Bytes", true)]
    [InlineData("none", false)]
    [InlineData("none, bytes", true)]
    public async Task DownloadAsync_AcceptRangesHeader_ReturnsWhetherItListsBytes(string acceptRanges, bool expected)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) };
        response.Headers.TryAddWithoutValidation("Accept-Ranges", acceptRanges).ShouldBeTrue();
        using var httpClient = CreateHttpClient(faker, response);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.AcceptsRanges.ShouldBe(expected);
    }

    [Fact]
    public async Task DownloadAsync_EmptyBody_ReturnsZeroLength()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(0);
        destination.Length.ShouldBe(0);
    }

    [Fact]
    public async Task DownloadAsync_ValidRequest_SetsSpanTagsAndDoesNotMarkItFailed()
    {
        // Arrange
        var (telemetry, _, span) = CreateTelemetrySubstitutes();
        span.IsRecording.Returns(true);
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://files.example.com:8443/flat/") };
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        span.Received(1).SetTag("http.request.method", HttpMethod.Get.Method);
        span.Received(1).SetTag("server.address", "files.example.com");
        span.Received(1).SetTag("server.port", 8443);
        span.Received(1).SetTag("url.path", "/flat/plikplaski/20261120.7z");
        span.Received(1).SetTag("http.response.status_code", 200);
        span.DidNotReceive().SetStatus(Arg.Any<OpenUrzednikSpanStatus>(), Arg.Any<string?>());
        span.DidNotReceive().SetTag("error.type", Arg.Any<string>());
        span.Received(1).Dispose();
    }

    [Fact]
    public async Task DownloadAsync_Always_NamesSpanAfterProfile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) });
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(Substitute.For<IOpenUrzednikSpan>());
        using var destination = new MemoryStream();

        // Act
        await CreateConnection(httpClient, new ClientTelemetry(traceSource: tracer), _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        tracer.ReceivedStartSpan(1, "test.http.get");
    }

    [Theory]
    [InlineData("plikplaski/20261120.7z")]
    [InlineData("/plikplaski/20261120.7z")]
    public async Task DownloadAsync_BaseAddressWithPath_KeepsBasePath(string relativePath)
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://files.example.com/flat/") };
        using var destination = new MemoryStream();

        // Act
        await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(relativePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://files.example.com/flat/plikplaski/20261120.7z"));
    }

    [Fact]
    public async Task DownloadAsync_ContentLengthAboveLimit_ReturnsSerializationErrorWithoutReadingTheBody()
    {
        // Arrange
        // Reading this body would fail: the declared length alone must reject it.
        var faker = new Faker().WithConstantSeed();
        using var bodyStream = new FailingStream(new IOException("The body was read."));
        var content = new StreamContent(bodyStream);
        content.Headers.ContentLength = 101;
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
        error.Message.ShouldBe("Test API response from plikplaski/20261120.7z exceeds the limit of 100 bytes.");
        error.Exception.ShouldBeNull();
        destination.Length.ShouldBe(0);
        logger.Received(1).Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} exceeds {limit} bytes",
            "provider", "test", "path", ArchivePath, "limit", 100L);
        span.Received(1).SetTag("error.type", SerializationError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Body exceeds limit");
    }

    [Fact]
    public async Task DownloadAsync_ContentLengthEqualToLimit_CopiesTheBody()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(100);
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(100);
        destination.ToArray().ShouldBe(body);
    }

    [Fact]
    public async Task DownloadAsync_BodyGrowsPastLimitWithoutContentLength_ReturnsSerializationErrorAndWritesOnlyTheBytesWithinIt()
    {
        // Arrange
        // Three reads of 10 bytes; the third takes the body past the limit of 25 and isn't written.
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        using var bodyStream = new ChunkedStream(body, 10);
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(bodyStream) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 25, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>().Message
            .ShouldBe("Test API response from plikplaski/20261120.7z exceeds the limit of 25 bytes.");
        destination.ToArray().ShouldBe(body.Take(20).ToArray());
        logger.Received(1).Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, null, "{provider} response from {path} exceeds {limit} bytes",
            "provider", "test", "path", ArchivePath, "limit", 25L);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Body exceeds limit");
    }

    [Fact]
    public async Task DownloadAsync_BodyExactlyAtLimitWithoutContentLength_CopiesTheBody()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        using var bodyStream = new ChunkedStream(body, 10);
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(bodyStream) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 30, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, typeof(HttpBadRequestError))]
    [InlineData(HttpStatusCode.Forbidden, typeof(HttpUnauthorizedError))]
    [InlineData(HttpStatusCode.NotFound, typeof(HttpNotFoundError))]
    [InlineData((HttpStatusCode)429, typeof(HttpRateLimitExceededError))] // TooManyRequests; an attribute argument must be a constant on .NET Framework
    [InlineData(HttpStatusCode.ServiceUnavailable, typeof(HttpServiceUnavailableError))]
    public async Task DownloadAsync_UnsuccessfulStatusCode_ReturnsTheErrorGetAsyncReturnsAndWritesNothing(HttpStatusCode statusCode, Type expectedType)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(statusCode) { Content = new ByteArrayContent([1, 2, 3]) });
        var (telemetry, _, span) = CreateTelemetrySubstitutes();
        span.IsRecording.Returns(true);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem();
        error.ShouldBeOfType(expectedType);
        error.ShouldBeAssignableTo<IOpenUrzednikHttpStatusCode>().ShouldNotBeNull().StatusCode.ShouldBe(statusCode);
        destination.Length.ShouldBe(0);
        span.Received(1).SetTag("http.response.status_code", (int)statusCode);
        span.Received(1).SetTag("error.type", error.Code);
    }

    [Fact]
    public async Task DownloadAsync_NotFoundStatusCode_ReturnsMessageWithAbsoluteRequestUri()
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound))) { BaseAddress = new Uri("https://files.example.com/flat/") };
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().Message.ShouldBe("Resource at https://files.example.com/flat/plikplaski/20261120.7z was not found.");
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "body")]
    [InlineData(HttpStatusCode.OK, "a body over the limit")]
    [InlineData(HttpStatusCode.NotFound, "")]
    public async Task DownloadAsync_AnyResponse_DisposesResponse(HttpStatusCode statusCode, string body)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var content = new DisposeTrackingContent(body);
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(statusCode) { Content = content });
        using var destination = new MemoryStream();

        // Act
        await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        content.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task DownloadAsync_HttpClientThrowsHttpRequestException_ReturnsConnectionFailedError()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var thrown = new HttpRequestException("Connection refused");
        using var httpClient = new HttpClient(new StubHttpMessageHandler(thrown)) { BaseAddress = new Uri(faker.Internet.UrlWithPath("https").TrimEnd('/') + '/') };
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>().Exception.ShouldBeSameAs(thrown);
    }

    [Fact]
    public async Task DownloadAsync_BodyReadExceedsTimeout_ReturnsRequestTimeoutErrorNamingTheTimeout()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var timeout = TimeSpan.FromMilliseconds(100);
        using var body = new NeverEndingStream(() => _timeProvider.Advance(timeout));
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider, timeout).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>();
        error.Timeout.ShouldBe(timeout);
        error.Message.ShouldBe("Test API did not respond to plikplaski/20261120.7z within 00:00:00.1000000.");
        var exception = error.Exception.ShouldBeAssignableTo<OperationCanceledException>().ShouldNotBeNull();
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, RestLogEvents.RequestTimedOut, exception, "{provider} request to {path} timed out after {timeout}",
            "provider", "test", "path", ArchivePath, "timeout", (TimeSpan?)timeout);
        span.Received(1).RecordException(exception);
        span.Received(1).SetTag("error.type", RequestTimeoutError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Timeout");
    }

    [Fact]
    public async Task DownloadAsync_DeadlineElapsesAfterPartOfTheBody_ReturnsRequestTimeoutErrorAndKeepsThePartWritten()
    {
        // Arrange
        // The deadline covers the whole download: headers and the first part arrive in time, the rest doesn't.
        var faker = new Faker().WithConstantSeed();
        var first = faker.Random.Bytes(10);
        using var stream = new PartialStream(first, async cancellationToken =>
        {
            _timeProvider.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        });
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMilliseconds(100))
            .DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromMilliseconds(100));
        destination.ToArray().ShouldBe(first);
    }

    [Fact]
    public async Task DownloadAsync_DeadlineElapsesDuringADestinationWrite_FinishesTheWriteAndReturnsRequestTimeoutError()
    {
        // Arrange
        // The write outlasts the deadline. It takes the caller's token, not the deadline's, so it finishes instead of throwing
        // OperationCanceledException to the caller, and the next read returns the timeout as a result (ADR-0031). Writing with the
        // deadline's token would make this test throw.
        var faker = new Faker().WithConstantSeed();
        var first = faker.Random.Bytes(10);
        using var stream = new PartialStream(first, cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(0);
        });
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        using var destination = new SlowWriteStream(_timeProvider, TimeSpan.FromMilliseconds(200));

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMilliseconds(50))
            .DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromMilliseconds(50));
        destination.Written.ShouldBe(first);
    }

    [Fact]
    public async Task DownloadAsync_BodyReadCancelledByTheStreamItself_ReturnsRequestTimeoutErrorWithoutLimit()
    {
        // Arrange: the stream cancels its own read; the deadline hasn't elapsed, so no limit is known
        var faker = new Faker().WithConstantSeed();
        using var stream = new FailingStream(new OperationCanceledException("The stream's own token."));
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMinutes(5)).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>();
        error.Timeout.ShouldBeNull();
        error.Message.ShouldBe("Test API request to plikplaski/20261120.7z timed out.");
    }

    [Theory]
    [InlineData("io")]
    [InlineData("http")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The lambda's task completes before the using ends: the test awaits it first.")]
    public async Task DownloadAsync_ConnectionFailsWhileBodyStreams_ReturnsConnectionFailedErrorAndKeepsThePartWritten(string failure)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var first = faker.Random.Bytes(10);
        Exception thrown = failure == "io" ? new IOException("Connection reset") : new HttpRequestException("Connection reset");
        using var stream = new PartialStream(first, _ => Task.FromException<int>(thrown));
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>();
        error.Exception.ShouldBeSameAs(thrown);
        error.Message.ShouldBe("Test API could not be reached for plikplaski/20261120.7z: Connection reset");
        destination.ToArray().ShouldBe(first);
        span.Received(1).RecordException(thrown);
        span.Received(1).SetTag("error.type", ConnectionFailedError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Network failure");
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ConnectionFailed, thrown, "{provider} could not be reached for {path}", "provider", "test", "path", ArchivePath);
    }

    [Fact]
    public async Task DownloadAsync_BodyShorterThanItsContentLength_ReturnsConnectionFailedErrorAndKeepsThePartWritten()
    {
        // Arrange
        // The body ends after 10 of its declared 30 bytes, as a connection closed early does on a handler that doesn't check the length
        // itself (.NET's own response stream throws an IOException instead).
        var faker = new Faker().WithConstantSeed();
        var first = faker.Random.Bytes(10);
        using var stream = new MemoryStream(first);
        var content = new StreamContent(stream);
        content.Headers.ContentLength = 30;
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>();
        error.Message.ShouldBe("Test API could not be reached for plikplaski/20261120.7z: The response ended after 10 of 30 bytes.");
        var exception = error.Exception.ShouldBeOfType<IOException>();
        destination.ToArray().ShouldBe(first);
        span.Received(1).RecordException(exception);
        span.Received(1).SetTag("error.type", ConnectionFailedError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Network failure");
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ConnectionFailed, exception, "{provider} could not be reached for {path}", "provider", "test", "path", ArchivePath);
    }

    [Fact]
    public async Task DownloadAsync_BodyLongerThanItsContentLength_CopiesTheWholeBody()
    {
        // Arrange: only a body that ends early is broken; .NET's own response stream never reads past the declared length
        var faker = new Faker().WithConstantSeed();
        var body = faker.Random.Bytes(30);
        using var stream = new MemoryStream(body);
        var content = new StreamContent(stream);
        content.Headers.ContentLength = 10;
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(ArchivePath, destination, 100, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(30);
        destination.ToArray().ShouldBe(body);
    }

    [Fact]
    public async Task DownloadAsync_CompressedBodyThatCannotBeDecompressed_ReturnsSerializationErrorAndLogsDecodingFailed()
    {
        // Arrange: GZipStream and DeflateStream throw InvalidDataException for corrupt data
        var faker = new Faker().WithConstantSeed();
        var thrown = new InvalidDataException("Corrupt data.");
        using var bodyStream = new FailingStream(thrown);
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(bodyStream) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<SerializationError>();
        error.Message.ShouldBe("Error when decoding response from plikplaski/20261120.7z");
        error.Exception.ShouldBeSameAs(thrown);
        logger.Received(1).Log(OpenUrzednikLogLevel.Error, RestLogEvents.DecodingFailed, thrown, "Failed to decode {provider} response from {path}", "provider", "test", "path", ArchivePath);
        span.Received(1).SetTag("error.type", SerializationError.ErrorCode);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("http")]
    public async Task DownloadAsync_OpeningTheBodyFails_ReturnsConnectionFailedError(string failure)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        Exception thrown = failure == "io" ? new IOException("Connection reset") : new HttpRequestException("Connection reset");
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new FailingOpenContent(thrown) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ConnectionFailedError>();
        error.Exception.ShouldBeSameAs(thrown);
        span.Received(1).RecordException(thrown);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Network failure");
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, RestLogEvents.ConnectionFailed, thrown, "{provider} could not be reached for {path}", "provider", "test", "path", ArchivePath);
    }

    public static TheoryData<string> DownloadAsynchronousSteps => new() { "send", "open", "read", "write", "error-body" };

    [SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The task completes before the instance is disposed: the test awaits it, or it has already completed.")]
    [Theory]
    [MemberData(nameof(DownloadAsynchronousSteps))]
    public async Task DownloadAsync_CallerHasSynchronizationContext_NeverResumesOnIt(string asynchronousStep)
    {
        // Arrange
        // Only the given step waits, for a gate opened after DownloadAsync has returned, so each await on the way to it suspends
        // while the caller's context is current.
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[] body = [1, 2, 3];
        using var gatedBody = new GatedStream(gate.Task, body);
        HttpContent content = asynchronousStep switch
        {
            "open" => new GatedContent(gate.Task, body),
            "read" or "error-body" => new StreamContent(gatedBody),
            _ => new ByteArrayContent(body),
        };
        // "error-body": a 400 whose message arrives only once the gate opens, so the error mapping suspends.
        using var response = new HttpResponseMessage(asynchronousStep == "error-body" ? HttpStatusCode.BadRequest : HttpStatusCode.OK) { Content = content };
        HttpMessageHandler handler = asynchronousStep == "send" ? new GatedHttpMessageHandler(gate.Task, response) : new StubHttpMessageHandler(response);
        using var httpClient = new HttpClient(handler);
        using var destination = new GatedWriteStream(asynchronousStep == "write" ? gate.Task : Task.CompletedTask);
        var sut = new RestRequestExecutor(httpClient, new Uri("https://files.example.com/flat/"), Profile);
        var context = new CountingSynchronizationContext();
        var callerContext = SynchronizationContext.Current;

        // Act
        Task<OpenUrzednik.Core.OpenUrzednikResult<RestDownload>> pending;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            pending = sut.DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(callerContext);
        }
        var completedBeforeGate = pending.IsCompleted;
        gate.SetResult(true);
        var result = await pending;

        // Assert
        completedBeforeGate.ShouldBeFalse();
        result.IsSuccess.ShouldBe(asynchronousStep != "error-body");
        destination.Written.ShouldBe(asynchronousStep == "error-body" ? [] : body);
        context.Posts.ShouldBe(0);
    }

    [Fact]
    public async Task DownloadAsync_OpeningTheBodyCancelledByTheContentItself_ReturnsRequestTimeoutErrorWithoutLimit()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ThrowingContent((_, _) => throw new OperationCanceledException("The content's own token."))
        });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMinutes(5)).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBeNull();
    }

    [Fact]
    public async Task DownloadAsync_OpeningTheBodyOutlastsTheDeadline_ReturnsRequestTimeoutErrorNamingTheTimeout()
    {
        // Arrange
        // The content gives up only after the deadline has elapsed (.NET's base content ignores the token; .NET Framework's wait
        // ends at the deadline through WaitAsync), so the limit is known either way.
        var faker = new Faker().WithConstantSeed();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ThrowingContent((_, _) =>
            {
                _timeProvider.Advance(TimeSpan.FromMilliseconds(300));
                throw new OperationCanceledException("Gave up.");
            })
        });
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider, TimeSpan.FromMilliseconds(50)).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>().Timeout.ShouldBe(TimeSpan.FromMilliseconds(50));
    }

    [Fact]
    public async Task DownloadAsync_CallerCancelsWhileBodyStreams_ThrowsOperationCanceledExceptionAndMarksSpanFailedWithOther()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var cts = new CancellationTokenSource();
        using var stream = new PartialStream(faker.Random.Bytes(10), async cancellationToken =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken);
            return 0;
        });
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new MemoryStream();

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => CreateConnection(httpClient, telemetry, _timeProvider, TimeSpan.FromMinutes(5))
            .DownloadAsync(ArchivePath, destination, 100, cancellationToken: cts.Token));

        // Assert
        span.DidNotReceive().RecordException(Arg.Any<Exception>());
        logger.ReceivedCalls().ShouldNotContain(call => call.GetMethodInfo().Name == "Log");
        span.Received(1).SetTag("error.type", "_OTHER");
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Unexpected exception");
    }

    [Fact]
    public async Task DownloadAsync_CallerCancelsWhileTheBodyOpens_ThrowsOperationCanceledException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var cts = new CancellationTokenSource();
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ThrowingContent(async (_, _) => { await cts.CancelAsync(); throw new OperationCanceledException(); })
        });
        using var destination = new MemoryStream();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => CreateConnection(httpClient, _telemetryProvider, _timeProvider)
            .DownloadAsync(ArchivePath, destination, 10, cancellationToken: cts.Token));
    }

    [Theory]
    [InlineData("io")]
    [InlineData("access")]
    public async Task DownloadAsync_DestinationWriteFails_PropagatesTheExceptionAndMarksSpanFailedWithOther(string failure)
    {
        // Arrange
        // The destination is the caller's stream (a full disk, a read-only file): its failures aren't the transport's.
        var faker = new Faker().WithConstantSeed();
        Exception thrown = failure == "io" ? new IOException("There is not enough space on the disk.") : new UnauthorizedAccessException("Access denied.");
        using var httpClient = CreateHttpClient(faker, new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        using var destination = new FailingWriteStream(thrown);

        // Act
        var exception = await Should.ThrowAsync<Exception>(() => CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync(ArchivePath, destination, 10, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeSameAs(thrown);
        logger.ReceivedCalls().ShouldNotContain(call => call.GetMethodInfo().Name == "Log");
        span.Received(1).SetTag("error.type", "_OTHER");
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, "Unexpected exception");
    }

    [Fact]
    public async Task DownloadAsync_DisplayPath_SendsRelativePathAndTagsDisplayPath()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(DisplayBaseAddress) };
        var (telemetry, _, span) = CreateTelemetrySubstitutes();
        span.IsRecording.Returns(true);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider).DownloadAsync("/" + IdentifierPath, "/" + DisplayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Value.Length.ShouldBe(3);
        handler.Request!.RequestUri!.ToString().ShouldBe(DisplayBaseAddress + IdentifierPath);
        span.Received(1).SetTag("url.path", "/api/search/nip/{nip}");
    }

    public static TheoryData<string> DownloadDisplayPathFailures => new() { "404", "500", "connection", "limit", "body-io", "timeout" };

    [Theory]
    [MemberData(nameof(DownloadDisplayPathFailures))]
    public async Task DownloadAsync_DisplayPathAndFailure_IdentifierAppearsNowhere(string failure)
    {
        // Arrange
        using var resetBody = new FailingStream(new IOException("Connection reset"));
        using var cancelledBody = new FailingStream(new OperationCanceledException());
        HttpMessageHandler handler = failure switch
        {
            "404" => new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound)),
            "500" => new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            "connection" => new StubHttpMessageHandler(new HttpRequestException("Connection refused")),
            "limit" => new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[11]) }),
            "body-io" => new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(resetBody) }),
            _ => new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(cancelledBody) }),
        };
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(DisplayBaseAddress) };
        var (telemetry, logger, span) = CreateTelemetrySubstitutes();
        logger.IsEnabled(Arg.Any<OpenUrzednikLogLevel>()).Returns(true);
        span.IsRecording.Returns(true);
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, telemetry, _timeProvider, TimeSpan.FromSeconds(10))
            .DownloadAsync(IdentifierPath, DisplayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem();
        var written = new List<string?> { error.Message, error.ToException().Message };
        written.AddRange(error.Metadata.Values.Select(value => value?.ToString()));
        written.AddRange(logger.ReceivedCalls().Concat(span.ReceivedCalls()).SelectMany(call => call.GetArguments()).Select(argument => argument?.ToString()));
        logger.ReceivedCalls().ShouldNotBeEmpty();
        written.ShouldAllBe(text => text == null || !text.Contains(Identifier));
    }

    [Fact]
    public async Task DownloadAsync_DisplayPathAndNotFound_ReturnsMessageWithDisplayUri()
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound))) { BaseAddress = new Uri(DisplayBaseAddress) };
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(IdentifierPath, DisplayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpNotFoundError>().Message.ShouldBe($"Resource at {DisplayBaseAddress}{DisplayPath} was not found.");
    }

    [Fact]
    public async Task DownloadAsync_DisplayPathAndBodyOverTheLimit_ReturnsMessageWithDisplayPath()
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[11]) }))
        {
            BaseAddress = new Uri(DisplayBaseAddress)
        };
        using var destination = new MemoryStream();

        // Act
        var result = await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(IdentifierPath, DisplayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().Message.ShouldBe($"Test API response from {DisplayPath} exceeds the limit of 10 bytes.");
    }

    [Fact]
    public async Task DownloadAsync_DisplayPath_AttachesDisplayUriToRequest()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri(DisplayBaseAddress) };
        using var destination = new MemoryStream();

        // Act
        await CreateConnection(httpClient, _telemetryProvider, _timeProvider).DownloadAsync(IdentifierPath, DisplayPath, destination, 10, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        DisplayUriRequestOption.TryGet(handler.Request!, out var displayUri).ShouldBeTrue();
        displayUri.ShouldBe(DisplayBaseAddress + DisplayPath);
    }
}
