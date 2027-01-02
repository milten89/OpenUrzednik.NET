using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// The repair of a day of the hot store (#554). DamagedHotStoreAsync's disk store keeps a damaged day, as an app's does: block 0 of its
// file fails, and the day opens.
public sealed partial class WhiteListFlatFileRefresherTest
{
    private const string SwapTag = "mf_white_list_flat_file.swap";

    private static WhiteListFlatFileHash HashInTheDamagedBlock => WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size]);

    [Fact]
    public async Task RepairAsync_DayInArchiveStore_ReplacesTheDamagedDayWithoutDownloading()
    {
        // Arrange
        var policy = new RecordingPolicy();
        _cold.Add(Day, await BinaryFileAsync());
        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory);
        var sut = CreateSut(hot, retentionPolicy: policy);

        // Act
        var result = await sut.RepairAsync(new DateTime(2019, 11, 21, 10, 0, 0), Token);

        // Assert: no retention, and no list for the limits.
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        (await hot.FindAsync(Day, [HashInTheDamagedBlock], Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);
        _requests.ShouldBe(0);
        policy.Contexts.ShouldBeEmpty();
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RepairAsync_DayThatFailsItsOpening_IsReplaced()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory, await HeaderDamagedBinaryFileAsync());
        (await hot.GetDayAsync(Day, Token)).Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<IntegrityCheckFailedError>();

        // Act
        var result = await CreateSut(hot).RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        (await hot.GetDayAsync(Day, Token)).Value.ShouldBe(result.Value.Day);
    }

    [Fact]
    public async Task RepairAsync_UndamagedDayInTheMemoryStore_IsReplacedToo()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        (await CreateSut().RefreshAsync(Day, Token)).IsSuccess.ShouldBeTrue();

        // Act
        var result = await CreateSut().RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RepairAsync_NoArchiveOfTheDay_DownloadsAndSavesItAsARefreshDoes()
    {
        // Arrange: the limits are exceeded, and a repair doesn't apply them.
        var ministry = new FakeArchiveStore();
        foreach (var older in new[] { D(18), D(19) })
        {
            _cold.Add(older, await BinaryFileAsync());
            ministry.Add(older, MinistryArchive());
        }

        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory);
        var sut = CreateSut(hot, ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { MaxArchiveDays = 1, MaxMinistryArchiveDays = 1 });

        // Act
        var result = await sut.RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        (await hot.FindAsync(Day, [HashInTheDamagedBlock], Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);
        _requests.ShouldBe(1);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        ministry[Day].ShouldBe(MinistryArchive());
        _cold.Days.Count.ShouldBe(3);
        ministry.Days.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepairAsync_ColdCacheOff_ReadsTheArchiveStoreButSavesNoDownloadToIt(bool archived)
    {
        // Arrange
        if (archived)
            _cold.Add(Day, await BinaryFileAsync());
        var sut = CreateSut(ReplaceableHotStore(), options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 });

        // Act
        var result = await sut.RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, archived ? WhiteListFlatFileRefreshSource.Archive : WhiteListFlatFileRefreshSource.Download);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
    }

    [Fact]
    public async Task RepairAsync_NoArchiveStore_Downloads()
    {
        // Arrange
        var sut = CreateSut(ReplaceableHotStore(), options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 }, withoutArchiveStore: true);

        // Act
        var result = await sut.RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        _requests.ShouldBe(1);
    }

    [Fact]
    public async Task RepairAsync_ArchiveStoreFails_ReturnsItsErrorWithoutDownloading()
    {
        // Arrange
        var error = new TestError("The archive store is down.");
        _cold.OpenError = error;
        var store = ReplaceableHotStore();

        // Act
        var result = await CreateSut(store).RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result).ShouldBeSameAs(error);
        _requests.ShouldBe(0);
        ShouldHaveChangedNoDay(store);
    }

    [Fact]
    public async Task RepairAsync_DayNotInHotStore_ReturnsNotFoundAndGetsNoDay()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());

        // Act
        var result = await CreateSut().RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileDayNotFoundError>(result).Date.ShouldBe(Day);
        _cold.Calls.ShouldBeEmpty();
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RepairAsync_HotStoreGetDayFails_ReturnsTheError()
    {
        // Arrange
        var error = new TestError("The hot store is down.");
        var store = ReplaceableHotStore();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(error));

        // Act
        var result = await CreateSut(store).RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result).ShouldBeSameAs(error);
        _cold.Calls.ShouldBeEmpty();
        _requests.ShouldBe(0);
    }

    [Theory]
    [InlineData("download", WhiteListFlatFileRefreshSource.Download, true)]
    [InlineData("previous", WhiteListFlatFileRefreshSource.PreviousArchive, false)]
    [InlineData("original", WhiteListFlatFileRefreshSource.MinistryArchive, true)]
    public async Task RepairAsync_DamagedArchive_ReplacesTheDayFromWhatRestoresIt(string from, WhiteListFlatFileRefreshSource source,
        bool replacedDamagedArchive)
    {
        // Arrange: the archive is damaged too; the download replaces it, or fails and leaves the day to the previous archive or the
        // ministry archive store's original (#628).
        _cold.Add(Day, await DamagedBinaryFileAsync());
        if (from == "previous")
            _cold.AddPrevious(Day, await BinaryFileAsync());
        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory);
        var sut = from == "download" ? CreateSut(hot) : ExpiredSutWith(from == "original" ? MinistryStoreWithTheOriginal() : new FakeArchiveStore(), hot);

        // Act
        var result = await sut.RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, source, replacedDamagedArchive);
        (await hot.FindAsync(Day, [HashInTheDamagedBlock], Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task RepairAsync_DamagedArchivesOfAnExpiredDay_ReturnsTheirErrorsAndKeepsTheStoredDay()
    {
        // Arrange: a restore would import the day with its damaged blocks (#553); the stored day may have fewer of them.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory);

        // Act
        var result = await ExpiredSut(store: hot, options: KeepPrevious).RepairAsync(Day, Token);

        // Assert: the errors as they are, without the refusal a store that takes damaged days out gets, and no archive read twice.
        result.IsFailure.ShouldBeTrue();
        result.Errors.Count.ShouldBe(2);
        result.Errors.ShouldAllBe(error => error is WhiteListFlatFileBlockDamagedError);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(await DamagedBinaryFileAsync());
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RepairAsync_ExpiredDayWithoutAnArchive_ReturnsTheDownloadsErrorAndKeepsTheStoredDay()
    {
        // Arrange
        var store = ReplaceableHotStore();

        // Act
        var result = await ExpiredSut(store: store).RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileExpiredError>(result);
        ShouldHaveChangedNoDay(store);
    }

    [Fact]
    public async Task RepairAsync_StoreThatReplaces_ReplacesInOneSwap()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var store = ReplaceableHotStore();
        var (tracer, spans) = SpansOf("repair", "replace", "import");

        // Act
        var result = await CreateSut(store, telemetry: new OpenUrzednikTelemetry { TraceSource = tracer }).RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        await ((IWhiteListFlatFileReplaceableStore)store).Received(1).ReplaceAsync(Arg.Is<WhiteListFlatFileDay>(day => day.Date == Day), Token);
        await store.DidNotReceive().DeleteDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
        await store.DidNotReceive().ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>());
        var (repair, replace, import) = (spans[0], spans[1], spans[2]);
        repair.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        repair.Received(1).SetTag("mf_white_list_flat_file.source", "archive");
        repair.Received(1).SetTag(SwapTag, "replace");
        replace.Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
        replace.Received(1).SetTag("mf_white_list_flat_file.active_count", (long)ArchiveFixtures.ActiveCount);
        replace.Received(1).SetTag("mf_white_list_flat_file.exempt_count", (long)ArchiveFixtures.ExemptCount);
        replace.DidNotReceive().SetStatus(OpenUrzednikSpanStatus.Error, Arg.Any<string?>());
        import.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task RepairAsync_StoreThatCantReplace_DeletesTheDayThenImportsIt()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var store = HotStore(hasDay: true, Day);
        var (tracer, spans) = SpansOf("repair", "replace", "import");

        // Act
        var result = await CreateSut(store, telemetry: new OpenUrzednikTelemetry { TraceSource = tracer }).RepairAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        Received.InOrder(() =>
        {
            store.DeleteDayAsync(Day, Token);
            store.ImportAsync(Arg.Is<WhiteListFlatFileDay>(day => day.Date == Day), Token);
        });
        spans[0].Received(1).SetTag(SwapTag, "delete_import");
        spans[1].ReceivedCalls().ShouldBeEmpty();
        spans[2].Received(1).SetTag("mf_white_list_flat_file.date", "2019-11-21");
    }

    [Fact]
    public async Task RepairAsync_ReplaceFails_ReturnsTheStoresErrorAndRecordsItOnBothSpans()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var error = new TestError("The hot store is full.");
        var store = ReplaceableHotStore();
        ((IWhiteListFlatFileReplaceableStore)store).ReplaceAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure(error));
        var (tracer, spans) = SpansOf("repair", "replace");

        // Act
        var result = await CreateSut(store, telemetry: new OpenUrzednikTelemetry { TraceSource = tracer }).RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result).ShouldBeSameAs(error);
        spans[0].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, Arg.Any<string?>());
        spans[1].Received(1).SetStatus(OpenUrzednikSpanStatus.Error, Arg.Any<string?>());
    }

    [Fact]
    public async Task RepairAsync_DeleteFails_ReturnsTheStoresErrorAndImportsNothing()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var error = new NotFoundError("The day is gone.");
        var store = HotStore(hasDay: true, Day);
        store.DeleteDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure(error));

        // Act
        var result = await CreateSut(store).RepairAsync(Day, Token);

        // Assert
        ShouldFailWith<NotFoundError>(result).ShouldBeSameAs(error);
        await store.DidNotReceive().ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RepairAsync_DamagedArchiveReplaced_LogsArchiveDamagedOnce()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(ReplaceableHotStore(), telemetry: new OpenUrzednikTelemetry { Logger = logger });

        // Act
        await sut.RepairAsync(Day, Token);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.ArchiveDamaged, null, ArchiveDamagedTemplate,
            "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode, "source", "download");
        logger.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task RepairAsync_Cancelled_ThrowsAndKeepsTheStoredDay()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        using var directory = new TempDirectory();
        using var hot = await DamagedHotStoreAsync(directory);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => CreateSut(hot).RepairAsync(Day, new CancellationToken(canceled: true)));
        (await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token)).ShouldBe(await DamagedBinaryFileAsync());
    }

    // A disk store that keeps damaged days, with the fixtures' day whose file is damaged: in block 0 by default. The caller disposes it.
    private static async Task<WhiteListFlatFileDiskStore> DamagedHotStoreAsync(TempDirectory directory, byte[]? file = null)
    {
        await File.WriteAllBytesAsync(directory.File("20191121.bin"), file ?? await DamagedBinaryFileAsync(), Token);
        return new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath });
    }

    private static void ShouldHaveChangedNoDay(IWhiteListFlatFileStore store)
        => store.ReceivedCalls().Select(call => call.GetMethodInfo().Name).ShouldBe([nameof(IWhiteListFlatFileStore.GetDayAsync)]);
}
