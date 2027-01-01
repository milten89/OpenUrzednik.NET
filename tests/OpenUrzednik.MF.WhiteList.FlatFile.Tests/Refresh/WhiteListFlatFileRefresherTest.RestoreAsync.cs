using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

public sealed partial class WhiteListFlatFileRefresherTest
{
    [Fact]
    public async Task RestoreAsync_DayInArchiveStore_ImportsItWithoutDownloading()
    {
        // Arrange
        var policy = new RecordingPolicy();
        _cold.Add(Day, await BinaryFileAsync());
        var sut = CreateSut(retentionPolicy: policy);

        // Act
        var result = await sut.RestoreAsync(new DateTime(2019, 11, 21, 10, 0, 0), Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeTrue();
        var context = policy.Contexts.ShouldHaveSingleItem();
        context.AddedDay.ShouldBe(Day);
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Restore);
        context.StoredDays.ShouldBe([Day]);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_PolicyDeletesDays_ReturnsThemInItsOrder()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var store = HotStore(hasDay: false, D(18), D(20), Day);
        var sut = CreateSut(store, retentionPolicy: new RecordingPolicy(static _ => [D(20), D(18)]));

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.Archive);
        result.Value.DeletedDays.ShouldBe([D(20), D(18)]);
        DeletedDays(store).ShouldBe([D(20), D(18)]);
    }

    [Fact]
    public async Task RestoreAsync_DayInHotStore_ImportsNothing()
    {
        // Arrange
        var policy = new RecordingPolicy();
        var sut = CreateSut(HotStore(hasDay: true, Day), retentionPolicy: policy);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.HotStore);
        result.Value.DeletedDays.ShouldBeEmpty();
        _cold.Calls.ShouldBeEmpty();
        var context = policy.Contexts.ShouldHaveSingleItem();
        context.AddedDay.ShouldBeNull();
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Restore);
    }

    [Fact]
    public async Task RestoreAsync_NoArchive_ReturnsNotFoundAndReadsNotTheMinistryStore()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        ministry.Add(Day, MinistryArchive());
        var policy = new RecordingPolicy();
        var sut = CreateSut(retentionPolicy: policy, ministryArchiveStore: ministry);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<NotFoundError>(result);
        ministry.Calls.ShouldBeEmpty();
        policy.Contexts.ShouldBeEmpty();
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RestoreAsync_ColdCacheOff_StillReadsTheArchiveStore()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveWithoutPrevious_ReturnsTheBlockDamage()
    {
        // Arrange: nothing replaces the damaged archive.
        var bytes = await BinaryFileAsync();
        bytes[BinaryDayFormat.HeaderLength] ^= 0xFF;
        _cold.Add(Day, bytes);
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result);
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_UnknownArchiveWithoutPrevious_ReturnsSerializationError()
    {
        // Arrange: nothing replaces the unknown archive.
        _cold.Add(Day, [1, 2, 3]);
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<SerializationError>(result);
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveWithTheColdCacheOff_ReplacesItInTheArchiveStore()
    {
        // Arrange: the cold cache is off for refreshes, but a restore reads the archive store, so the download replaces it there.
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download, replacedDamagedArchive: true);
        _requests.ShouldBe(1);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        _cold.Previous(Day).ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveAndDownloadFails_RestoresTheValidPrevious()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, await BinaryFileAsync());
        Respond = static () => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        var sut = CreateSut();

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayInAnotherHotStore_ReturnsTheDamageFirst()
    {
        // Arrange: 40 days later the ministry no longer has the day, so its download fails; a hot store outside the library never gets
        // a day with damaged blocks (#553).
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var store = HotStore(hasDay: false);
        var sut = ExpiredSut(days: 40, store: store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the first error says the stored archive is damaged, not that the store lacks the day.
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(WhiteListFlatFileExpiredError)]);
        result.Errors[0].ShouldNotBeAssignableTo<NotFoundError>();
        _cold[Day].ShouldBe(damaged);
        await store.DidNotReceive().ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>());
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDay_ImportsTheDayWithItsDamagedBlocks()
    {
        // Arrange: block 0 holds both lists of the fixtures' day; the download fails and there is no previous archive.
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var sut = ExpiredSut();

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
        var found = await _hot.FindAsync(Day, [WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size])], Token);
        found.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BinaryDayFormat.ActiveListOffset);
        _cold[Day].ShouldBe(damaged);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveAfterMidnightInWarsawOnDay31_ImportsTheDayWithItsDamagedBlocks()
    {
        // Arrange: 23:30 UTC on day 30 is 00:30 on day 31 in Warsaw (CET), so the day is more than 30 days back there, though not in UTC.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var clock = new FakeTimeProvider(new DateTimeOffset(2019, 12, 21, 23, 30, 0, TimeSpan.Zero));
        var sut = new WhiteListFlatFileRefresher(ClientAt(clock), _hot, _cold, timeProvider: clock);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayForADiskStoreThatRefusesIt_ReturnsTheRefusalWithoutOpeningItAgain(
        WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the store would refuse the day after its decode and copy, so the refresher refuses it before them.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath, DamagedDay = damagedDay });
        var sut = ExpiredSut(store: store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the refusal, then the errors so far (the archive's damage, the download's failure).
        var error = result.Errors[0].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BinaryDayFormat.ActiveListOffset);
        error.Message.ShouldBe(DamagedDayNotTried);
        result.Errors[1].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Message.ShouldNotBe(DamagedDayNotTried);
        result.Errors.Count.ShouldBe(3);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveAndPreviousBlockDamagedForADiskStoreThatRefusesDamagedDays_RefusesWithTheArchivesBlock()
    {
        // Arrange: the archive's block 0 (both lists) and the previous archive's block 1 (the active index) are damaged; the archive
        // would be imported, so its block is the refused one.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var previous = await BinaryFileAsync();
        previous[BinaryDayFormat.ActiveListOffset + 4096] ^= 0xFF;
        _cold.AddPrevious(Day, previous);
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = directory.FullPath,
            DamagedDay = WhiteListFlatFileDamagedDay.Remove,
        });
        var sut = ExpiredSut(store: store, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.Select(error => ((WhiteListFlatFileBlockDamagedError)error).Offset)
            .ShouldBe([BinaryDayFormat.ActiveListOffset, BinaryDayFormat.ActiveListOffset, BinaryDayFormat.ActiveListOffset + 4096]);
        result.Errors[0].Message.ShouldBe(DamagedDayNotTried);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveMasksDamagedForADiskStoreThatRefusesDamagedDays_RefusesWithTheMasksBlockBeforeTheDamage()
    {
        // Arrange: a damaged masks block can't be imported in part either, and the refresher doesn't read the archive again to find out.
        var masksDamaged = await MasksDamagedBinaryFileAsync();
        _cold.Add(Day, masksDamaged);
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = directory.FullPath,
            DamagedDay = WhiteListFlatFileDamagedDay.Quarantine,
        });
        var sut = ExpiredSut(store: store, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        var masksBlock = MasksBlockOffset(masksDamaged);
        result.Errors.Select(error => ((WhiteListFlatFileBlockDamagedError)error).Offset).ShouldBe([masksBlock, masksBlock]);
        result.Errors[0].Message.ShouldBe(DamagedDayNotTried);
        result.Errors[1].Message.ShouldNotBe(DamagedDayNotTried);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveMasksAndPreviousListDamagedForADiskStoreThatRefusesDamagedDays_RefusesWithTheArchivesMasksBlock()
    {
        // Arrange: the refusal names the block of the first archive whose check failed on a block, the archive's.
        var masksDamaged = await MasksDamagedBinaryFileAsync();
        _cold.Add(Day, masksDamaged);
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = directory.FullPath,
            DamagedDay = WhiteListFlatFileDamagedDay.Remove,
        });
        var sut = ExpiredSut(store: store, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        var masksBlock = MasksBlockOffset(masksDamaged);
        result.Errors.Select(error => ((WhiteListFlatFileBlockDamagedError)error).Offset).ShouldBe([masksBlock, masksBlock, BinaryDayFormat.ActiveListOffset]);
        result.Errors[0].Message.ShouldBe(DamagedDayNotTried);
    }

    private const string DamagedDayNotTried =
        "A block of the day's archive doesn't match its checksum, and the hot store doesn't take a day with damaged blocks (its DamagedDay isn't Keep), so the refresher didn't try to import the day in part.";

    // The offset of the block a binary day file's masks start in.
    private static long MasksBlockOffset(byte[] file)
        => BlockTable.Offset(BlockTable.Of(System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(BinaryDayFormat.MasksOffsetOffset))));

    [Fact]
    public async Task RestoreAsync_HeaderDamagedArchiveOfAnExpiredDayForADiskStoreThatRefusesDamagedDays_ReturnsTheDamage()
    {
        // Arrange: nothing could be imported in part, so there is nothing to refuse.
        _cold.Add(Day, await HeaderDamagedBinaryFileAsync());
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
        {
            Directory = directory.FullPath,
            DamagedDay = WhiteListFlatFileDamagedDay.Remove,
        });
        var sut = ExpiredSut(store: store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the damage, then the download's failure.
        result.Errors[0].ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        result.Errors.ShouldNotContain(error => error is WhiteListFlatFileBlockDamagedError);
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveOfADay30DaysBack_ReturnsTheDamage()
    {
        // Arrange: the ministry still keeps a day 30 days back (WhiteListFlatFileExpiredError's rule), so nothing is imported in part.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSut(days: 30);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors[0].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        (await HotHasDayAsync()).ShouldBeFalse();
        _cold.Calls.Count(call => call == nameof(IWhiteListFlatFileArchiveStore.OpenAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveAndPreviousOfAnExpiredDayBlockDamaged_ImportsTheArchive()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveHeaderDamagedAndPreviousBlockDamaged_ImportsThePrevious()
    {
        // Arrange: the archive's header no longer matches its checksum, so only the previous archive can be imported in part.
        _cold.Add(Day, await HeaderDamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive, damagedBlockCount: 1);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveMasksDamagedAndPreviousBlockDamaged_ImportsThePrevious()
    {
        // Arrange: the archive fails on a damaged block, but of its masks, so it can't be imported in part either.
        _cold.Add(Day, await MasksDamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive, damagedBlockCount: 1);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveBlockDamagedAndPreviousHeaderDamaged_ReturnsBothErrorsWhenTheArchiveFailsAgain()
    {
        // Arrange: the archive's masks block and the previous archive's header are damaged.
        _cold.Add(Day, await MasksDamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await HeaderDamagedBinaryFileAsync());
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the previous archive's own check didn't fail on a block, so it isn't opened a third time.
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(WhiteListFlatFileChecksumMismatchError)]);
        (await HotHasDayAsync()).ShouldBeFalse();
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveHeaderDamagedWithoutPrevious_ReturnsTheDamageAndOpensNothingAgain()
    {
        // Arrange
        _cold.Add(Day, await HeaderDamagedBinaryFileAsync());
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        (await HotHasDayAsync()).ShouldBeFalse();
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveBlockDamagedAndPreviousFailsToOpen_ImportsTheArchive()
    {
        // Arrange: the previous archive's open fails with the store's own error, which follows the damage.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.OpenPreviousError = new OpenUrzednik.TestCommon.TestError("Disk.");
        var sut = ExpiredSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
    }

    [Theory]
    [InlineData("fails")]
    [InlineData("unknown")]
    public async Task RestoreAsync_DamagedArchiveThatCantBeOpenedAgain_ReturnsTheDamage(string again)
    {
        // Arrange: the archive store fails the second open, or returns bytes no format reads.
        var store = Substitute.For<IWhiteListFlatFileArchiveStore>();
        var damaged = await DamagedBinaryFileAsync();
        using var first = new MemoryStream(damaged);
        using var unknown = new MemoryStream([1, 2, 3]);
        var second = again == "fails"
            ? OpenUrzednikResult.Failure<Stream>(new OpenUrzednik.TestCommon.TestError("Disk."))
            : OpenUrzednikResult.Success<Stream>(unknown);
        store.OpenAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<Stream>(first), second);
        store.OpenPreviousAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<Stream>(new NotFoundError("No archive.")));
        var sut = ExpiredSut(archiveStore: store, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        (await HotHasDayAsync()).ShouldBeFalse();
        await store.Received(2).OpenAsync(Day, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreAsync_DamagedMinistryArchiveOfAnExpiredDay_ReturnsTheDamageWithoutOpeningItAsABinaryFile()
    {
        // Arrange: the ministry's .7z decodes into a file whose first block is then changed; a .7z can't be imported in part.
        _cold.Add(Day, MinistryArchive());
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var client = ClientAt(new FakeTimeProvider(Now.AddDays(31)), afterDecoding: static path =>
        {
            var bytes = File.ReadAllBytes(path);
            bytes[BinaryDayFormat.ActiveListOffset] ^= 0x01;
            File.WriteAllBytes(path, bytes);
        }, telemetry: new OpenUrzednikTelemetry { Logger = logger });
        var sut = ExpiredSut(archiveFormat: new WhiteListFlatFileMinistryArchiveFormat(), options: KeepPrevious, client: client);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the client rejected only the archive, never a binary day file.
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        (await HotHasDayAsync()).ShouldBeFalse();
        logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IOpenUrzednikLogger.Log)).Select(call => call.GetArguments()[7])
            .ShouldBe([nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync)]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_HotStoreGetDayFails_ReturnsTheError()
    {
        // Arrange
        var store = HotStore(hasDay: false);
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(new OpenUrzednik.TestCommon.TestError("Broke.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<OpenUrzednik.TestCommon.TestError>(result);
        _cold.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_HotListFails_ReturnsTheError()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var store = HotStore(hasDay: false);
        store.ListDaysAsync(Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(new OpenUrzednik.TestCommon.TestError("Broke.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<OpenUrzednik.TestCommon.TestError>(result);
    }

    [Fact]
    public void RestoreAsync_NoArchiveStore_ThrowsSynchronously()
    {
        // Arrange
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 }, withoutArchiveStore: true);

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => { _ = sut.RestoreAsync(Day, Token); }).Message.ShouldBe("The refresher has no archive store to restore from.");
    }

    [Fact]
    public async Task RestoreAsync_ArchiveAndPreviousDamagedWithAnOriginal_RestoresTheOriginalAndReplacesTheArchive()
    {
        // Arrange: the download fails (today's day isn't published), and the previous archive is damaged too (#628).
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, await HeaderDamagedBinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the original's encoding replaces the damaged archive, which stays as the previous one; the failed previous goes.
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        _requests.ShouldBe(1);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        _cold.Previous(Day).ShouldBe(damaged);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync),
            nameof(IWhiteListFlatFileArchiveStore.ReplaceAsync)]);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        ministry[Day].ShouldBe(MinistryArchive());
        (await HotHasDayAsync()).ShouldBeTrue();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveDamagedWithAnOriginalAndKeepPrevious_RestoresTheOriginalAndWritesNoStore()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive);
        _requests.ShouldBe(0);
        _cold[Day].ShouldBe(damaged);
        _cold.Previous(Day).ShouldBeNull();
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        (await HotHasDayAsync()).ShouldBeTrue();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveDamagedWithAnOriginalAndKeepPrevious_DeletesTheOriginalsCopyBeforeTheImport()
    {
        // Arrange: nothing is encoded from the original, so its copy in the work directory goes once it is decoded.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var store = HotStore(hasDay: false);
        var workFiles = -1;
        store.ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            workFiles = _work.Files().Length;
            return OpenUrzednikResult.Success();
        });
        var sut = CreateSut(store, ministryArchiveStore: MinistryStoreWithTheOriginal(), options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: only the day's file is left while the hot store imports it.
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.MinistryArchive);
        workFiles.ShouldBe(1);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveOfAnExpiredDayDamagedWithAnOriginal_RestoresTheOriginalBeforeTheLastResort()
    {
        // Arrange: #553's last resort would import the day with its damaged block; the checked original comes first.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSutWith(MinistryStoreWithTheOriginal());

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        (await _hot.FindAsync(Day, [WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size])], Token)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task RestoreAsync_ValidPreviousAndAnOriginal_RestoresThePreviousWithoutOpeningTheOriginal()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await BinaryFileAsync());
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        ministry.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveDamagedWithoutAnOriginal_ReturnsTheDamageAsWithoutTheMinistryStore()
    {
        // Arrange: the ministry archive store doesn't have the day, so the step is skipped.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var ministry = new FakeArchiveStore();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveOfAnExpiredDayDamagedWithoutAnOriginal_ImportsTheDayWithItsDamagedBlocks()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var ministry = new FakeArchiveStore();
        var sut = ExpiredSutWith(ministry);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
    }

    [Theory]
    [InlineData("checksum-missing.7z", typeof(WhiteListFlatFileChecksumMissingError))]
    [InlineData("malformed-json.7z", typeof(SerializationError))]
    [InlineData("another-day.7z", typeof(WhiteListFlatFileDateMismatchError))]
    public async Task RestoreAsync_ArchiveAndPreviousDamagedAndTheOriginalFails_ReturnsTheDamageFirstAndTheOriginalsErrorLast(string fixture, Type errorType)
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await HeaderDamagedBinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var ministry = new FakeArchiveStore();
        ministry.Add(Day, ArchiveFixtures.Bytes(fixture));
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the archive's damage, the download's failure, the previous archive's damage, then the original's error.
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(WhiteListFlatFileNotPublishedError),
            typeof(WhiteListFlatFileChecksumMismatchError), errorType]);
        (await HotHasDayAsync()).ShouldBeFalse();
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ReplaceAsync));
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_ArchiveOfAnExpiredDayDamagedAndTheOriginalDamaged_ImportsTheDayWithItsDamagedBlocks()
    {
        // Arrange: the original's error follows the damage, which stays first for #553's last resort.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var ministry = new FakeArchiveStore();
        ministry.Add(Day, ArchiveFixtures.Bytes("checksum-wrong.7z"));
        var sut = ExpiredSutWith(ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("checksum-wrong.7z")]
    public async Task RestoreAsync_ArchiveHeaderOfAnExpiredDayAndPreviousBlockDamagedWithoutAValidOriginal_ImportsThePrevious(string? original)
    {
        // Arrange: the original is missing or fails its check, and only the previous archive can be imported in part (#553).
        _cold.Add(Day, await HeaderDamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        var ministry = new FakeArchiveStore();
        if (original is not null)
            ministry.Add(Day, ArchiveFixtures.Bytes(original));
        var sut = ExpiredSutWith(ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive, damagedBlockCount: 1);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
    }

    [Fact]
    public async Task RestoreAsync_ArchiveDamagedAndTheMinistryStoreFails_ReturnsItsErrorAfterTheDamage()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var ministry = MinistryStoreWithTheOriginal();
        var failure = new OpenUrzednik.TestCommon.TestError("Disk.");
        ministry.OpenError = failure;
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.Count.ShouldBe(2);
        result.Errors[0].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        result.Errors[1].ShouldBeSameAs(failure);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayForADiskStoreThatRefusesItWithAnOriginal_RestoresTheOriginal(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange: the store wouldn't take the day with its damaged block, but takes the checked original.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        using var directory = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath, DamagedDay = damagedDay });
        var sut = ExpiredSutWith(MinistryStoreWithTheOriginal(), store);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        (await store.GetDayAsync(Day, Token)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayInAnotherHotStoreWithAnOriginal_RestoresTheOriginal()
    {
        // Arrange: a hot store outside the library never gets a day with damaged blocks, but gets the checked original.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var store = HotStore(hasDay: false);
        var sut = ExpiredSutWith(MinistryStoreWithTheOriginal(), store, KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.MinistryArchive);
        await store.Received(1).ImportAsync(Arg.Is<WhiteListFlatFileDay>(day => day.DamagedBlocks.Length == 0), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreAsync_ArchiveMasksOfAnExpiredDayDamagedWithAnOriginal_RestoresTheOriginal()
    {
        // Arrange: damaged masks can't be imported in part, but the original holds them.
        _cold.Add(Day, await MasksDamagedBinaryFileAsync());
        var sut = ExpiredSutWith(MinistryStoreWithTheOriginal(), options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive);
    }

    [Fact]
    public async Task RestoreAsync_OriginalRestoredAndTheReplaceFails_ReturnsTheStoresError()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var failure = new OpenUrzednik.TestCommon.TestError("Full.");
        _cold.ReplaceError = failure;
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut(ministryArchiveStore: MinistryStoreWithTheOriginal());

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(failure);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_OriginalRestoredForAColdCacheOfMinistryArchives_ReplacesTheArchiveWithTheOriginal()
    {
        // Arrange: the cold cache keeps the ministry's .7z, so the original itself replaces the damaged one.
        var damaged = ArchiveFixtures.Bytes("checksum-wrong.7z");
        _cold.Add(Day, damaged);
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut(archiveFormat: new WhiteListFlatFileMinistryArchiveFormat(), ministryArchiveStore: MinistryStoreWithTheOriginal());

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        _cold[Day].ShouldBe(MinistryArchive());
        _cold.Previous(Day).ShouldBe(damaged);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_CancelledWhileTheOriginalIsRead_ThrowsAndLeavesTheStoresAsTheyWere()
    {
        // Arrange: the original's first read cancels the call.
        var damaged = await DamagedBinaryFileAsync();
        var previous = await HeaderDamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, previous);
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        using var cancellation = new CancellationTokenSource();
        using var original = new CancelingStream(MinistryArchive(), cancellation, cancelAtRead: 1);
        var ministry = Substitute.For<IWhiteListFlatFileArchiveStore>();
        ministry.OpenAsync(Day, Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<Stream>(original));
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.RestoreAsync(Day, cancellation.Token));

        // Assert
        _cold[Day].ShouldBe(damaged);
        _cold.Previous(Day).ShouldBe(previous);
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ReplaceAsync));
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("open", typeof(IOException))]
    [InlineData("read", typeof(IOException))]
    [InlineData("decode", typeof(FileNotFoundException))]
    public async Task RestoreAsync_OriginalOfAnExpiredDayFailsOnTheFileSystem_ThrowsWithoutTheLastResort(string step, Type exceptionType)
    {
        // Arrange: #553's last resort could import the day, but a local file-system failure isn't a result (ADR-0027). The store fails to
        // open the original, a read of it fails, or the file decoded from it is gone before its check opens it.
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var failure = new IOException("Disk.");
        using var original = new TrickleStream(MinistryArchive(), 81_920, failure: step == "read" ? failure : null);
        var ministry = Substitute.For<IWhiteListFlatFileArchiveStore>();
        ministry.OpenAsync(Day, Arg.Any<CancellationToken>()).Returns(_ => step == "open" ? throw failure : OpenUrzednikResult.Success<Stream>(original));
        var clock = ExpiredClock(31);
        var client = ClientAt(clock, afterDecoding: step == "decode" ? File.Delete : null);
        var sut = new WhiteListFlatFileRefresher(client, _hot, _cold, ministryArchiveStore: ministry, timeProvider: clock);

        // Act
        var thrown = await Should.ThrowAsync<IOException>(() => sut.RestoreAsync(Day, Token));

        // Assert: the archive isn't opened a second time, for the last resort, and no store is written.
        thrown.ShouldBeOfType(exceptionType);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync)]);
        _cold[Day].ShouldBe(damaged);
        ministry.ReceivedCalls().ShouldHaveSingleItem().GetMethodInfo().Name.ShouldBe(nameof(IWhiteListFlatFileArchiveStore.OpenAsync));
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }
}
