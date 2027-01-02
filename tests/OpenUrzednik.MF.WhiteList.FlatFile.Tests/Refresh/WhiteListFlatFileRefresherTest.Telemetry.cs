using System.Net;

using NSubstitute;

using OpenUrzednik.Core;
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
        var (tracer, spans) = SpansOf(SpanNames);
        return (tracer, spans[0], spans[1], spans[2]);
    }

    // A tracer that returns a recording span of its own for each of the refresher's span names, and another one for every other name.
    private static (IOpenUrzednikTraceSource Tracer, IOpenUrzednikSpan[] Spans) SpansOf(params string[] names)
    {
        var tracer = Substitute.For<IOpenUrzednikTraceSource>();
        tracer.ReturnsSpan(Substitute.For<IOpenUrzednikSpan>());
        var spans = names.Select(name =>
        {
            var span = Substitute.For<IOpenUrzednikSpan>();
            span.IsRecording.Returns(true);
            tracer.ReturnsSpan("mf_white_list_flat_file.refresh." + name, span);
            return span;
        }).ToArray();
        return (tracer, spans);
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

    private const string DamagedDayImportedTemplate =
        "MF White List flat file of {date} imported from {source} with {damagedBlocks} damaged blocks; the lookups that read them fail";

    [Fact]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayImported_LogsDamagedDayImportedAndTagsTheBlocks()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = ExpiredSut(options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the source tags follow the steps, the last one the day's.
        result.Value.DamagedBlockCount.ShouldBe(1);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DamagedDayImported, null, DamagedDayImportedTemplate,
            "date", "2019-11-21", "source", "archive", "damagedBlocks", 1L);
        logger.ReceivedCalls().Count().ShouldBe(1);
        restore.Received(1).SetTag("mf_white_list_flat_file.damaged_blocks", 1L);
        SourceTags(restore).ShouldBe(["archive", "previous_archive", "archive"]);
    }

    [Fact]
    public async Task RestoreAsync_DamagedPreviousArchiveImported_LogsThePreviousArchiveAsTheSource()
    {
        // Arrange
        _cold.Add(Day, await HeaderDamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = ExpiredSut(options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        await sut.RestoreAsync(Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DamagedDayImported, null, DamagedDayImportedTemplate,
            "date", "2019-11-21", "source", "previous_archive", "damagedBlocks", 1L);
        logger.ReceivedCalls().Count().ShouldBe(1);
        restore.Received(1).SetTag("mf_white_list_flat_file.damaged_blocks", 1L);
        SourceTags(restore).ShouldBe(["archive", "previous_archive", "previous_archive"]);
    }

    [Fact]
    public async Task RestoreAsync_DamagedDayRefusedByTheHotStore_LogsNothingAndReturnsTheRefusal()
    {
        // Arrange: a disk store that removes damaged days doesn't import one with damaged blocks.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        using var directory = new OpenUrzednik.TestCommon.TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = directory.FullPath,
            DamagedDay = WhiteListFlatFileDamagedDay.Remove,
        });
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = ExpiredSut(store: store, options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.Count.ShouldBe(2);
        result.Errors[0].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Message.ShouldStartWith("A block of the day's archive");
        logger.ReceivedCalls().ShouldBeEmpty();
        restore.DidNotReceive().SetTag("mf_white_list_flat_file.damaged_blocks", Arg.Any<long>());
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveUndamagedWhenOpenedAgain_RestoresTheDayWithoutTheLogOrTheTag()
    {
        // Arrange: the first read of the archive failed on a block, the second finds none damaged (the failure didn't come back).
        var store = Substitute.For<IWhiteListFlatFileArchiveStore>();
        using var first = new MemoryStream(await DamagedBinaryFileAsync());
        using var second = new MemoryStream(await BinaryFileAsync());
        store.OpenAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<Stream>(first), OpenUrzednikResult.Success<Stream>(second));
        store.OpenPreviousAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<Stream>(new NotFoundError("No archive.")));
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = ExpiredSut(archiveStore: store, telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        logger.ReceivedCalls().ShouldBeEmpty();
        restore.DidNotReceive().SetTag("mf_white_list_flat_file.damaged_blocks", Arg.Any<long>());
    }

    [Fact]
    public async Task RestoreAsync_PreviousArchiveUndamagedWhenOpenedAgain_LogsTheArchivesDamageAsARestoreFromThePrevious()
    {
        // Arrange: the archive's header is damaged, the previous archive's first read failed on a block and its second finds none.
        var store = Substitute.For<IWhiteListFlatFileArchiveStore>();
        using var archive = new MemoryStream(await HeaderDamagedBinaryFileAsync());
        using var first = new MemoryStream(await DamagedBinaryFileAsync());
        using var second = new MemoryStream(await BinaryFileAsync());
        store.OpenAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<Stream>(archive));
        store.OpenPreviousAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<Stream>(first), OpenUrzednikResult.Success<Stream>(second));
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = ExpiredSut(archiveStore: store, options: KeepPrevious, telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "previous_archive");
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveOfAnExpiredDay_ImportsTheDayAndTagsTheRefreshWithTheBlocks()
    {
        // Arrange: the cold cache's damaged archive, whose download fails (DamagedArchive's default, Redownload), and no previous archive.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, refresh, _, _) = Spans();
        var sut = ExpiredSut(telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
        refresh.Received(1).SetTag("mf_white_list_flat_file.damaged_blocks", 1L);
        SourceTags(refresh).Last().ShouldBe("archive");
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.DamagedDayImported, null, DamagedDayImportedTemplate,
            "date", "2019-11-21", "source", "archive", "damagedBlocks", 1L);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    // The values of the span's source tags, in order.
    private static List<string?> SourceTags(IOpenUrzednikSpan span)
        => span.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IOpenUrzednikSpan.SetTag) && Equals(call.GetArguments()[0], "mf_white_list_flat_file.source"))
            .Select(call => call.GetArguments()[1] as string)
            .ToList();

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

    [Fact]
    public async Task RestoreAsync_OriginalRestored_LogsArchiveDamagedOnceAndTagsTheMinistryArchive()
    {
        // Arrange: the archive's damage, the failed download, the missing previous archive, then the original (#628).
        _cold.Add(Day, await DamagedBinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = CreateSut(ministryArchiveStore: MinistryStoreWithTheOriginal(),
            telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.MinistryArchive);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "ministry_archive");
        logger.ReceivedCalls().Count().ShouldBe(1);
        SourceTags(restore).ShouldBe(["archive", "download", "previous_archive", "ministry_archive"]);
        restore.DidNotReceive().SetTag("mf_white_list_flat_file.damaged_blocks", Arg.Any<long>());
    }

    [Fact]
    public async Task RefreshAsync_OriginalRestoredWithKeepPrevious_LogsArchiveDamagedAndTagsTheMinistryArchive()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, refresh, _, _) = Spans();
        var sut = CreateSut(ministryArchiveStore: MinistryStoreWithTheOriginal(), options: KeepPrevious,
            telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "ministry_archive");
        logger.ReceivedCalls().Count().ShouldBe(1);
        SourceTags(refresh).ShouldBe(["archive", "previous_archive", "ministry_archive"]);
    }

    [Fact]
    public async Task RestoreAsync_NoOriginal_NeitherLogsNorTagsTheMinistryArchive()
    {
        // Arrange: the ministry archive store doesn't have the day.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = CreateSut(ministryArchiveStore: new FakeArchiveStore(), options: KeepPrevious,
            telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        logger.ReceivedCalls().ShouldBeEmpty();
        SourceTags(restore).ShouldBe(["archive", "previous_archive"]);
    }

    [Fact]
    public async Task RestoreAsync_MinistryStoreFails_TagsTheMinistryArchiveAsTheLastSource()
    {
        // Arrange: the ministry archive store has the day but fails to open it, unlike a store without the day (the test above).
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var ministry = MinistryStoreWithTheOriginal();
        ministry.OpenError = new OpenUrzednik.TestCommon.TestError("Disk.");
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (tracer, _, restore, _) = Spans();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious,
            telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        logger.ReceivedCalls().ShouldBeEmpty();
        SourceTags(restore).ShouldBe(["archive", "previous_archive", "ministry_archive"]);
    }

    [Fact]
    public async Task RestoreAsync_OriginalRestoredAndTheReplaceFails_LogsNothing()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.ReplaceError = new OpenUrzednik.TestCommon.TestError("Full.");
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(ministryArchiveStore: MinistryStoreWithTheOriginal(), telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        logger.ReceivedCalls().ShouldBeEmpty();
    }
}
