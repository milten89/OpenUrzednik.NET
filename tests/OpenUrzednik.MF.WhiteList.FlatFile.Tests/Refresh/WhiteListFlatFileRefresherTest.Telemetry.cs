using System.Net;

using NSubstitute;

using OpenUrzednik.Core.Telemetry;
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
