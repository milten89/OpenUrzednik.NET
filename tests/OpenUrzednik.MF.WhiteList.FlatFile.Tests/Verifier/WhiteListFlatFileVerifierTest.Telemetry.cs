using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

// Spans, tags, log events and the duration metric of the checks (ADR-0025, ADR-0027): the day, the candidate count, the list and whether
// a mask matched, never an identifier or a hash.
public sealed partial class WhiteListFlatFileVerifierTest
{
    [Fact]
    public async Task CheckNipBankAccountAsync_VirtualAccount_TagsTheSpan()
    {
        // Arrange
        var (_, span, tracer) = TelemetrySubstitutes();
        var store = SubstituteStore(matches: [WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.Active(0)]);
        var sut = CreateSut(store, traceSource: tracer);

        // Act
        await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        tracer.ReceivedStartSpan(1, "mf_white_list_flat_file.check.nip_bank_account");
        span.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        span.Received(1).SetTag("mf_white_list_flat_file.transformation_count", 5000);
        span.Received(1).SetTag("mf_white_list_flat_file.candidate_count", 1);
        span.Received(1).SetTag("mf_white_list_flat_file.list", "active");
        span.Received(1).SetTag("mf_white_list_flat_file.virtual_account", true);
        span.DidNotReceive().SetTag("error.type", Arg.Any<string>());
        span.Received(1).Dispose();
    }

    [Fact]
    public async Task CheckNipAsync_Exempt_TagsTheSpan()
    {
        // Arrange
        var (_, span, tracer) = TelemetrySubstitutes();
        var sut = CreateSut(SubstituteStore(matches: WhiteListFlatFileMatch.Exempt(0)), traceSource: tracer);

        // Act
        await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        tracer.ReceivedStartSpan(1, "mf_white_list_flat_file.check.nip");
        span.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        span.Received(1).SetTag("mf_white_list_flat_file.list", "exempt");
        span.Received(1).SetTag("mf_white_list_flat_file.virtual_account", false);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.candidate_count", Arg.Any<int>());
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_NotInTheFile_TagsListNone()
    {
        // Arrange
        var (_, span, tracer) = TelemetrySubstitutes();
        var sut = CreateSut(SubstituteStore(), traceSource: tracer);

        // Act
        await sut.CheckNipBankAccountAsync("9810000054", "70102035709724546729803218", Day, Token);

        // Assert
        span.Received(1).SetTag("mf_white_list_flat_file.candidate_count", 0);
        span.Received(1).SetTag("mf_white_list_flat_file.list", "none");
        span.Received(1).SetTag("mf_white_list_flat_file.virtual_account", false);
    }

    [Fact]
    public async Task CheckNipAsync_SpanNotRecording_DoesNotFormatTheDay()
    {
        // Arrange
        var (_, span, tracer) = TelemetrySubstitutes();
        span.IsRecording.Returns(false);
        var sut = CreateSut(SubstituteStore(), traceSource: tracer);

        // Act
        await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        span.DidNotReceive().SetTag("mf_white_list_flat_file.date", Arg.Any<string>());
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_DayNotInTheStore_LogsAWarningAndRecordsTheError()
    {
        // Arrange
        var (logger, span, tracer) = TelemetrySubstitutes();
        var sut = CreateSut(new WhiteListFlatFileMemoryStore(), logger, tracer);

        // Act
        await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, Arg.Is<OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.DayNotFound),
            null, Arg.Any<string>(), "date", "2019-11-21", "operation", nameof(WhiteListFlatFileVerifier.CheckNipBankAccountAsync));
        span.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
    }

    [Fact]
    public async Task CheckNipAsync_StoreFails_LogsAWarningWithTheCode()
    {
        // Arrange
        var (logger, span, tracer) = TelemetrySubstitutes();
        var store = SubstituteStore(DayInfo with { Masks = ["bad"] });
        var sut = CreateSut(store, logger, tracer);

        // Act
        await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, Arg.Is<OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.StoreFailed),
            null, Arg.Any<string>(), "operation", nameof(WhiteListFlatFileVerifier.CheckNipAsync), "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode);
        span.Received(1).SetTag("error.type", IntegrityCheckFailedError.ErrorCode);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task CheckNipAsync_AppStoreFailsWithAnAsyncLocalChanged_LogsInTheStoresContext(bool getDayFails, bool later)
    {
        // Arrange: a store whose failing method isn't async and leaves an AsyncLocal changed when it returns, as one that starts an activity
        // for its task to end leaves Activity.Current. The failure's log entry is written in that context (#631).
        var ambient = new AsyncLocal<string?>();
        var logged = new List<string?>();
        var (logger, _, _) = TelemetrySubstitutes();
        logger.When(l => l.Log(OpenUrzednikLogLevel.Warning, Arg.Any<OpenUrzednikEventId>(), Arg.Any<Exception?>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()))
            .Do(_ => logged.Add(ambient.Value));
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = new TestError("The store failed.");
        var store = SubstituteStore();
        if (getDayFails)
            store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(_ => Fail<WhiteListFlatFileDayInfo>());
        else
            store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>()).Returns(_ => Fail<WhiteListFlatFileMatch>());
        var sut = CreateSut(store, logger);

        // Act
        var check = sut.CheckNipAsync("1810004094", Day, Token);
        var completedAtOnce = check.IsCompleted;
        gate.SetResult(true);
        var result = await check;

        // Assert
        completedAtOnce.ShouldBe(!later);
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
        logged.ShouldBe(["the store's"]);

        Task<OpenUrzednikResult<T>> Fail<T>()
        {
            ambient.Value = "the store's";
            return later ? FailLaterAsync<T>() : Task.FromResult(OpenUrzednikResult.Failure<T>(error));
        }

        async Task<OpenUrzednikResult<T>> FailLaterAsync<T>()
        {
            await gate.Task;
            return OpenUrzednikResult.Failure<T>(error);
        }
    }

    [Fact]
    public async Task CheckNipAsync_InvalidNip_LogsValidationFailedAtDebug()
    {
        // Arrange
        var (logger, span, tracer) = TelemetrySubstitutes();
        var sut = CreateSut(SubstituteStore(), logger, tracer);

        // Act
        await sut.CheckNipAsync("1234567890", Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Debug, Arg.Is<OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.ValidationFailed),
            null, Arg.Any<string>(), "operation", nameof(WhiteListFlatFileVerifier.CheckNipAsync));
        span.Received(1).SetTag("error.type", ValidationError.ErrorCode);
    }

    [Fact]
    public async Task CheckNipAsync_DebugOff_DoesNotLogTheValidation()
    {
        // Arrange
        var (logger, _, tracer) = TelemetrySubstitutes();
        logger.IsEnabled(OpenUrzednikLogLevel.Debug).Returns(false);
        var sut = CreateSut(SubstituteStore(), logger, tracer);

        // Act
        await sut.CheckNipAsync("1234567890", Day, Token);

        // Assert
        logger.DidNotReceive().Log(Arg.Any<OpenUrzednikLogLevel>(), Arg.Any<OpenUrzednikEventId>(), Arg.Any<Exception?>(), Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData(nameof(WhiteListFlatFileVerifier.CheckNipBankAccountAsync), "mf_white_list_flat_file.check.nip_bank_account")]
    [InlineData(nameof(WhiteListFlatFileVerifier.CheckNipAsync), "mf_white_list_flat_file.check.nip")]
    public async Task AnyCheck_Success_RecordsTheDurationWithoutServerTags(string method, string operation)
    {
        // Arrange
        var metrics = new RecordingMetrics();
        var sut = CreateSut(SubstituteStore(), metrics: metrics);

        // Act
        await Check(sut, method);

        // Assert
        var (name, tags) = metrics.Recorded.ShouldHaveSingleItem();
        name.ShouldBe("openurzednik.client.operation.duration");
        tags.ShouldBe(new Dictionary<string, object?>
        {
            ["openurzednik.operation"] = operation,
            ["openurzednik.provider"] = "mf_white_list_flat_file",
        });
    }

    [Theory]
    [InlineData(nameof(WhiteListFlatFileVerifier.CheckNipBankAccountAsync))]
    [InlineData(nameof(WhiteListFlatFileVerifier.CheckNipAsync))]
    public async Task AnyCheck_DayNotInTheStore_RecordsTheErrorType(string method)
    {
        // Arrange
        var metrics = new RecordingMetrics();
        var sut = CreateSut(new WhiteListFlatFileMemoryStore(), metrics: metrics);

        // Act
        await Check(sut, method);

        // Assert
        metrics.Recorded.ShouldHaveSingleItem().Tags["error.type"].ShouldBe(NotFoundError.ErrorCode);
    }

    [Fact]
    public async Task AnyCheck_SpanRecordingWithoutMetrics_MarksAThrowingCheckFailed()
    {
        // Arrange: metrics passed as disabled; left out, the check would get the process-wide meter on .NET, enabled until a first
        // measurement creates its instrument and then only while a listener is (#544), so the path would depend on the other tests run.
        var (_, span, tracer) = TelemetrySubstitutes();
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns<Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>>>(_ => throw new IOException("Disk."));
        var sut = CreateSut(store, traceSource: tracer, metrics: NullOpenUrzednikMetrics.Instance);

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => sut.CheckNipAsync("1810004094", Day, Token));
        span.Received(1).SetTag("error.type", "_OTHER");
    }

    [Fact]
    public async Task AnyCheck_SpanNotRecordingWithoutMetrics_DoesNotMarkAThrowingCheck()
    {
        // Arrange: nobody records the span or the metric, so the check doesn't track its completion. Metrics passed as disabled,
        // as in AnyCheck_SpanRecordingWithoutMetrics_MarksAThrowingCheckFailed: the process-wide meter would fail it when run alone (#544).
        var (_, span, tracer) = TelemetrySubstitutes();
        span.IsRecording.Returns(false);
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns<Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>>>(_ => throw new IOException("Disk."));
        var sut = CreateSut(store, traceSource: tracer, metrics: NullOpenUrzednikMetrics.Instance);

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => sut.CheckNipAsync("1810004094", Day, Token));
        span.DidNotReceive().SetTag("error.type", Arg.Any<string>());
        span.Received(1).Dispose();
    }

    [Fact]
    public async Task AnyCheck_SpanWithoutTiming_RecordsTheDurationOnTheTimeProvider()
    {
        // Arrange: the store takes 3 seconds on the given clock; the span can't report its own duration.
        var (_, _, tracer) = TelemetrySubstitutes();
        var time = new FakeTimeProvider();
        var store = SubstituteStore();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            time.Advance(TimeSpan.FromSeconds(3));
            return OpenUrzednikResult.Success(DayInfo);
        });
        double? seconds = null;
        var metrics = Substitute.For<IOpenUrzednikMetrics>();
        metrics.IsEnabled(Arg.Any<string>()).Returns(true);
        metrics.When(m => m.Record(Arg.Any<IOpenUrzednikMeasurement>()))
            .Do(call => seconds = call.Arg<IOpenUrzednikMeasurement>().ShouldBeAssignableTo<IOpenUrzednikHistogramMeasurement>()!.Value);
        var sut = new WhiteListFlatFileVerifier(store, options: null, time, new OpenUrzednikTelemetry { TraceSource = tracer, Metrics = metrics });

        // Act
        await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        seconds.ShouldBe(3);
    }

    private static Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> Check(WhiteListFlatFileVerifier sut, string method)
        => method == nameof(WhiteListFlatFileVerifier.CheckNipAsync)
            ? sut.CheckNipAsync("1810004094", Day, Token)
            : sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

    private static (IOpenUrzednikLogger Logger, IOpenUrzednikSpan Span, IOpenUrzednikTraceSource Tracer) TelemetrySubstitutes()
    {
        var logger = Substitute.For<IOpenUrzednikLogger>();
        logger.IsEnabled(Arg.Any<OpenUrzednikLogLevel>()).Returns(true);
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(true);
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(span);
        return (logger, span, tracer);
    }
}
