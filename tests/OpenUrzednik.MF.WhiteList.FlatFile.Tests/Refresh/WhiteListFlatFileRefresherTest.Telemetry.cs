using System.Net;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

public sealed partial class WhiteListFlatFileRefresherTest
{
    private static readonly string[] SpanNames = ["refresh", "restore", "import"];

    private static (IOpenUrzednikTraceSource Tracer, IOpenUrzednikSpan Refresh, IOpenUrzednikSpan Restore, IOpenUrzednikSpan Import) Spans()
    {
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(Substitute.For<IOpenUrzednikSpan>());
        var spans = SpanNames.Select(name =>
        {
            var span = Substitute.For<IOpenUrzednikSpan>();
            span.IsRecording.Returns(true);
            tracer.ReturnsSpan("mf_white_list_flat_file.refresh." + name, span);
            return span;
        }).ToArray();
        return (tracer, spans[0], spans[1], spans[2]);
    }

    [Fact]
    public async Task RefreshAsync_Download_TracesTheRefreshAndTheImport()
    {
        // Arrange
        var (tracer, refresh, _, import) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        refresh.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        refresh.Received(1).SetTag("mf_white_list_flat_file.source", "download");
        import.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        import.Received(1).SetTag("mf_white_list_flat_file.active_count", (long)ArchiveFixtures.ActiveCount);
        import.Received(1).SetTag("mf_white_list_flat_file.exempt_count", (long)ArchiveFixtures.ExemptCount);
        refresh.DidNotReceive().SetStatus(OpenUrzednikSpanStatus.Error, Arg.Any<string?>());
    }

    [Fact]
    public async Task RefreshAsync_ColdCache_TagsTheArchiveAsTheSource()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var (tracer, refresh, _, _) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        refresh.Received(1).SetTag("mf_white_list_flat_file.source", "archive");
        refresh.DidNotReceive().SetTag("mf_white_list_flat_file.source", "download");
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveDownloaded_TagsTheDownloadAsTheSource()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var (tracer, refresh, _, _) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        Received.InOrder(() =>
        {
            refresh.SetTag("mf_white_list_flat_file.source", "archive");
            refresh.SetTag("mf_white_list_flat_file.source", "download");
        });
    }

    [Fact]
    public async Task RestoreAsync_PreviousArchiveRestored_TagsThePreviousArchiveAsTheSource()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await BinaryFileAsync());
        var (tracer, _, restore, _) = Spans();
        var sut = CreateSut(options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RestoreAsync(Day, Token);

        // Assert
        restore.Received(1).SetTag("mf_white_list_flat_file.source", "previous_archive");
        restore.DidNotReceive().SetTag("mf_white_list_flat_file.source", "download");
    }

    private const string ArchiveDamagedTemplate =
        "MF White List flat file archive of {date} in the archive store is damaged: {code}; the day came from {source}";

    [Fact]
    public async Task RefreshAsync_DamagedArchiveDownloaded_LogsArchiveDamagedOnce()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.Value.ReplacedDamagedArchive.ShouldBeTrue();
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "download");
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task RestoreAsync_PreviousArchiveRestored_LogsArchiveDamagedOnce()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await BinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.PreviousArchive);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "previous_archive");
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveReplaceFails_LogsNothing()
    {
        // Arrange: the download works, but the store can't replace the damaged archive, and the day has no previous archive.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.ReplaceError = new OpenUrzednik.TestCommon.TestError("Full.");
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        logger.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefreshAsync_NoDamagedArchive_LogsNothing(bool fromArchive)
    {
        // Arrange: a plain download, or a good archive in the cold cache.
        if (fromArchive)
            _cold.Add(Day, await BinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        logger.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_DayInHotStore_TagsTheHotStoreAsTheSource()
    {
        // Arrange
        var (tracer, refresh, _, import) = Spans();
        var sut = CreateSut(HotStore(hasDay: true, Day), telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        refresh.Received(1).SetTag("mf_white_list_flat_file.source", "hot_store");
        import.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_DayInHotStore_TagsTheHotStoreAsTheSource()
    {
        // Arrange
        var (tracer, _, restore, import) = Spans();
        var sut = CreateSut(HotStore(hasDay: true, Day), telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RestoreAsync(Day, Token);

        // Assert
        restore.Received(1).SetTag("mf_white_list_flat_file.source", "hot_store");
        import.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_Failure_RecordsTheErrorOnTheRefreshSpan()
    {
        // Arrange
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var (tracer, refresh, _, _) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        refresh.Received(1).SetTag("error.type", result.Errors[0].Code);
        refresh.Received(1).SetStatus(OpenUrzednikSpanStatus.Error, result.Errors[0].Message);
    }

    [Fact]
    public async Task RefreshAsync_LimitFails_RecordsTheErrorOnTheRefreshSpan()
    {
        // Arrange
        _cold.ListError = new OpenUrzednik.TestCommon.TestError("Broke.");
        var (tracer, refresh, _, _) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        refresh.Received(1).SetTag("error.type", OpenUrzednik.TestCommon.TestError.ErrorCode);
    }

    [Fact]
    public async Task RefreshAsync_ImportFails_RecordsTheErrorOnTheImportSpan()
    {
        // Arrange
        var store = HotStore(hasDay: false);
        store.ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>())
            .Returns(Core.OpenUrzednikResult.Failure(new OpenUrzednik.TestCommon.TestError("Full.")));
        var (tracer, refresh, _, import) = Spans();
        var sut = CreateSut(store, telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        import.Received(1).SetTag("error.type", OpenUrzednik.TestCommon.TestError.ErrorCode);
        refresh.Received(1).SetTag("error.type", OpenUrzednik.TestCommon.TestError.ErrorCode);
    }

    [Fact]
    public async Task RestoreAsync_Archive_TracesTheRestoreAndTheImport()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var (tracer, refresh, restore, import) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        await sut.RestoreAsync(Day, Token);

        // Assert
        restore.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        import.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        refresh.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_Failure_RecordsTheErrorOnTheRestoreSpan()
    {
        // Arrange
        var (tracer, _, restore, _) = Spans();
        var sut = CreateSut(telemetry: new OpenUrzednikTelemetry { TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        restore.Received(1).SetTag("error.type", result.Errors[0].Code);
    }
}
