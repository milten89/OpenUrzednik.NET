using System.Net;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// Spans, tags, log events and the duration metric of every method (ADR-0025, ADR-0027): days, sizes and counts, never a hash.
public sealed partial class WhiteListFlatFileDownloadClientTest
{
    public static TheoryData<string, string> Methods => new()
    {
        { nameof(WhiteListFlatFileDownloadClient.DownloadAsync), "mf_white_list_flat_file.download.download" },
        { nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync), "mf_white_list_flat_file.download.open_archive" },
        { nameof(WhiteListFlatFileDownloadClient.OpenBinaryAsync), "mf_white_list_flat_file.download.open_binary" },
    };

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_Success_TagsTheSpanWithTheDayAndTheCounts(string method, string spanName)
    {
        // Arrange
        var (_, span, _, tracer) = CreateTelemetrySubstitutes();

        // Act
        var result = await CallAsync(method, Day, traceSource: tracer);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        tracer.ReceivedStartSpan(1, spanName);
        span.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        span.Received(1).SetTag("mf_white_list_flat_file.active_count", (long)ArchiveFixtures.ActiveCount);
        span.Received(1).SetTag("mf_white_list_flat_file.exempt_count", (long)ArchiveFixtures.ExemptCount);
        span.DidNotReceive().SetTag("error.type", Arg.Any<string>());
        span.Received(1).Dispose();
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_SpanNotRecording_DoesNotFormatTheDay(string method, string spanName)
    {
        // Arrange
        var (_, span, _, tracer) = CreateTelemetrySubstitutes();
        span.IsRecording.Returns(false);

        // Act
        await CallAsync(method, Day, traceSource: tracer);

        // Assert
        tracer.ReceivedStartSpan(1, spanName);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.date", Arg.Any<string>());
    }

    [Fact]
    public async Task DownloadAsync_Success_TagsTheArchiveLengthAndTheHttpSpan()
    {
        // Arrange
        var (_, span, httpSpan, tracer) = CreateTelemetrySubstitutes();

        // Act
        await CallAsync(nameof(WhiteListFlatFileDownloadClient.DownloadAsync), Day, traceSource: tracer);

        // Assert
        span.Received(1).SetTag("mf_white_list_flat_file.archive_length", (long)ArchiveFixtures.Bytes("valid.7z").Length);
        httpSpan.Received(1).SetTag("url.path", "/plikplaski/20191121.7z");
        httpSpan.Received(1).SetTag("server.address", "wykazpodatnikowvat.mf.gov.pl");
    }

    [Fact]
    public async Task OpenArchiveAsync_Success_TagsTheArchiveLength()
    {
        // Arrange
        var (_, span, _, tracer) = CreateTelemetrySubstitutes();

        // Act
        await CallAsync(nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync), Day, traceSource: tracer);

        // Assert
        span.Received(1).SetTag("mf_white_list_flat_file.archive_length", (long)ArchiveFixtures.Bytes("valid.7z").Length);
        tracer.DidNotReceiveStartSpan("mf_white_list_flat_file.http.get");
    }

    [Fact]
    public async Task OpenBinaryAsync_Success_TagsTheFileLength()
    {
        // Arrange
        var (_, span, _, tracer) = CreateTelemetrySubstitutes();
        var length = (await BinaryFileAsync()).Length;

        // Act
        await CallAsync(nameof(WhiteListFlatFileDownloadClient.OpenBinaryAsync), Day, traceSource: tracer);

        // Assert
        span.Received(1).SetTag("mf_white_list_flat_file.file_length", (long)length);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_FileOfAnotherDay_LogsFileRejectedAndRecordsTheError(string method, string spanName)
    {
        // Arrange: the archive and the file hold 2019-11-21; the download of another day is a served archive of that day too
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();

        // Act
        var result = await CallAsync(method, Day.AddDays(-1), logger, tracer, serveAnyDay: true);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem();
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.FileRejected, null, "MF White List flat file of {date} rejected by {operation}: {code}",
            "date", "2019-11-20", "operation", method, "code", IntegrityCheckFailedError.ErrorCode);
        span.Received(1).SetTag("error.type", IntegrityCheckFailedError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, error.Message);
        tracer.ReceivedStartSpan(1, spanName);
    }

    [Fact]
    public async Task OpenArchiveAsync_ArchiveOverTheLimit_LogsFileRejectedAndRecordsTheError()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateSut(logger, tracer, maxArchiveLength: 10);
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.FileRejected, null, "MF White List flat file of {date} rejected by {operation}: {code}",
            "date", "2019-11-21", "operation", "OpenArchiveAsync", "code", SerializationError.ErrorCode);
        span.Received(1).SetTag("error.type", SerializationError.ErrorCode);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.archive_length", Arg.Any<long>());
    }

    [Fact]
    public async Task OpenBinaryAsync_FileOverTheLimit_LogsFileRejectedAndRecordsTheError()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateSut(logger, tracer, maxBinaryLength: 10);
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        await sut.OpenBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.FileRejected, null, "MF White List flat file of {date} rejected by {operation}: {code}",
            "date", "2019-11-21", "operation", "OpenBinaryAsync", "code", SerializationError.ErrorCode);
        span.Received(1).SetTag("error.type", SerializationError.ErrorCode);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.file_length", Arg.Any<long>());
    }

    [Fact]
    public async Task DownloadAsync_InvalidDate_LogsValidationFailedAndRecordsTheError()
    {
        // Arrange
        var (logger, span, _, tracer) = CreateTelemetrySubstitutes();

        // Act
        var result = await CallAsync(nameof(WhiteListFlatFileDownloadClient.DownloadAsync), Day.AddDays(2), logger, tracer);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Debug, WhiteListFlatFileEvents.ValidationFailed, null, "Validation failed for {operation}",
            "operation", "DownloadAsync");
        span.Received(1).SetTag("error.type", ValidationError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, result.Errors[0].Message);
        tracer.DidNotReceiveStartSpan("mf_white_list_flat_file.http.get");
    }

    [Fact]
    public async Task DownloadAsync_InvalidDateDebugOff_DoesNotLog()
    {
        // Arrange
        var (logger, _, _, tracer) = CreateTelemetrySubstitutes();
        logger.IsEnabled(OpenUrzednikLogLevel.Debug).Returns(false);

        // Act
        await CallAsync(nameof(WhiteListFlatFileDownloadClient.DownloadAsync), Day.AddDays(2), logger, tracer);

        // Assert
        logger.DidNotReceive().Log(Arg.Any<OpenUrzednikLogLevel>(), Arg.Any<OpenUrzednikEventId>(), Arg.Any<Exception?>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task DownloadAsync_NotPublished_RecordsTheErrorOnBothSpans()
    {
        // Arrange
        var (logger, span, httpSpan, tracer) = CreateTelemetrySubstitutes();
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.NotFound), out _, logger, tracer);

        // Act
        var result = await sut.DownloadAsync(Day, TestContext.Current.CancellationToken);

        // Assert
        span.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
        span.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, result.Errors[0].Message);
        httpSpan.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.archive_length", Arg.Any<long>());
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_Success_RecordsTheDurationWithTheProvider(string method, string spanName)
    {
        // Arrange
        var metrics = new RecordingMetrics();

        // Act
        await CallAsync(method, Day, metrics: metrics);

        // Assert
        var (name, tags) = metrics.Recorded.ShouldHaveSingleItem();
        name.ShouldBe("openurzednik.client.operation.duration");
        tags["openurzednik.operation"].ShouldBe(spanName);
        tags["openurzednik.provider"].ShouldBe("mf_white_list_flat_file");
        tags["server.address"].ShouldBe("wykazpodatnikowvat.mf.gov.pl");
        tags.ShouldNotContainKey("error.type");
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_FileOfAnotherDay_RecordsTheDurationWithTheErrorType(string method, string spanName)
    {
        // Arrange
        var metrics = new RecordingMetrics();

        // Act
        await CallAsync(method, Day.AddDays(-1), metrics: metrics, serveAnyDay: true);

        // Assert
        var (_, tags) = metrics.Recorded.ShouldHaveSingleItem();
        tags["openurzednik.operation"].ShouldBe(spanName);
        tags["error.type"].ShouldBe(IntegrityCheckFailedError.ErrorCode);
    }

    // Calls a method on the fixtures' archive (served, or as a stream) or binary file; a download of another day than the fixtures' is
    // answered 404 unless serveAnyDay.
    private async Task<OpenUrzednikResult<WhiteListFlatFileDay>> CallAsync(string method, DateTime date, IOpenUrzednikLogger? logger = null,
        IOpenUrzednikTraceSource? traceSource = null, IOpenUrzednikMetrics? metrics = null, bool serveAnyDay = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        switch (method)
        {
            case nameof(WhiteListFlatFileDownloadClient.DownloadAsync):
                var response = date == Day || serveAnyDay ? Archive("valid.7z") : new HttpResponseMessage(HttpStatusCode.NotFound);
                return await CreateSut(response, out _, logger, traceSource, metrics).DownloadAsync(date, cancellationToken);
            case nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync):
                using (var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z")))
                    return await CreateSut(logger, traceSource, metrics).OpenArchiveAsync(date, archive, cancellationToken);
            default:
                using (var file = new MemoryStream(await BinaryFileAsync()))
                    return await CreateSut(logger, traceSource, metrics).OpenBinaryAsync(date, file, cancellationToken);
        }
    }
}
