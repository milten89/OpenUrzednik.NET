using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

public sealed partial class WhiteListFlatFileRefresherTest
{
    [Fact]
    public async Task RefreshAsync_DayNowhere_DownloadsKeepsTheBinaryFileAndImports()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        _requests.ShouldBe(1);
        (await HotHasDayAsync()).ShouldBeTrue();
        _cold.Days.ShouldBe([Day]);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_DayInHotStore_ImportsNothing()
    {
        // Arrange
        var policy = new RecordingPolicy();
        var store = HotStore(hasDay: true, Day);
        var sut = CreateSut(store, retentionPolicy: policy);

        // Act
        var result = await sut.RefreshAsync(new DateTime(2019, 11, 21, 18, 0, 0), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Day.Date.ShouldBe(Day);
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.HotStore);
        result.Value.DeletedDays.ShouldBeEmpty();
        result.Value.ReplacedDamagedArchive.ShouldBeFalse();
        _requests.ShouldBe(0);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync)]);
        await store.DidNotReceive().ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>());
        var context = policy.Contexts.ShouldHaveSingleItem();
        context.AddedDay.ShouldBeNull();
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Refresh);
        context.StoredDays.ShouldBe([Day]);
    }

    [Fact]
    public async Task RefreshAsync_BinaryFileInColdCache_RestoresWithoutDownloading()
    {
        // Arrange
        _cold.Add(Day, await BinaryFileAsync());
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeTrue();
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.SaveAsync));
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_MinistryArchiveInColdCache_RestoresWithoutDownloading()
    {
        // Arrange: kept with the other built-in format before.
        _cold.Add(Day, MinistryArchive());
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheArchiveUnknownWithoutPrevious_ReturnsTheErrorWithoutDownloading()
    {
        // Arrange: nothing replaces the unknown archive.
        _cold.Add(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<SerializationError>(result);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchive_DownloadsTheDayAgainAndKeepsTheDamagedArchiveAsPrevious()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download, replacedDamagedArchive: true);
        _requests.ShouldBe(1);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        _cold.Previous(Day).ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeTrue();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_UnknownArchive_DownloadsTheDayAgain()
    {
        // Arrange
        _cold.Add(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download, replacedDamagedArchive: true);
        _cold.Previous(Day).ShouldBe([1, 2, 3, 4, 5, 6, 7, 8, 9]);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveAndDownloadFails_ReturnsBothErrorsAndKeepsTheArchive()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.Errors.Count.ShouldBe(2);
        result.Errors[0].ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        result.Errors[1].ShouldBeOfType<WhiteListFlatFileNotPublishedError>();
        _cold[Day].ShouldBe(damaged);
        _cold.Previous(Day).ShouldBeNull();
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveAndDownloadFails_RestoresTheValidPrevious()
    {
        // Arrange: the ministry's server fails, so the day comes from the archive before the damaged one.
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, await BinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveDownloadAndPreviousFail_ReturnsEveryError()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(WhiteListFlatFileNotPublishedError), typeof(SerializationError)]);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveKeepPrevious_RestoresTheValidPreviousWithoutDownloading()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, await BinaryFileAsync());
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        _requests.ShouldBe(0);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveKeepPreviousAndPreviousDamaged_ReturnsBothErrors()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(SerializationError)]);
        _requests.ShouldBe(0);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchivePreviousOpenFails_ReturnsTheStoreErrorAfterTheDamage()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.OpenPreviousError = new TestError("The cold cache broke.");
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(TestError)]);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchiveReplaceFails_ReturnsTheStoreErrorWithoutImporting()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.ReplaceError = new TestError("The cold cache broke.");
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_ArchiveFormatFails_ReturnsItsErrorWithoutRecovering()
    {
        // Arrange: an error that isn't a damaged archive (a format of the app's own that can't reach its key, say).
        _cold.Add(Day, await BinaryFileAsync());
        var format = Substitute.For<IWhiteListFlatFileArchiveFormat>();
        format.DecodeAsync(Arg.Any<DateTime>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<WhiteListFlatFileArchiveContent>(new TestError("The key is gone.")));
        var sut = CreateSut(archiveFormat: format);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _requests.ShouldBe(0);
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.OpenPreviousAsync));
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOpenFails_ReturnsTheErrorWithoutDownloading()
    {
        // Arrange
        _cold.OpenError = new TestError("The cold cache broke.");
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOff_NeitherReadsNorWritesTheArchiveStore()
    {
        // Arrange
        _cold.Add(D(20), [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        _requests.ShouldBe(1);
        _cold.Calls.ShouldBeEmpty();
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOffWithoutArchiveStore_DownloadsAndImports()
    {
        // Arrange
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 }, withoutArchiveStore: true);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        (await HotHasDayAsync()).ShouldBeTrue();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_DownloadFails_KeepsEverything()
    {
        // Arrange: today's file isn't published yet.
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileNotPublishedError>(result);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync)]);
        (await HotHasDayAsync()).ShouldBeFalse();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheSaveFails_ReturnsTheErrorAndImportsNothing()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        _cold.SaveError = new TestError("The cold cache is full.");
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the original saved before stays.
        ShouldFailWith<TestError>(result);
        (await HotHasDayAsync()).ShouldBeFalse();
        ministry.Days.ShouldBe([Day]);
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_MinistryStoreSaveFails_ChangesNothingAndTheNextRefreshSavesBoth()
    {
        // Arrange
        var ministry = new FakeArchiveStore { SaveError = new TestError("The ministry store is full.") };
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var failed = await sut.RefreshAsync(Day, Token);
        ministry.SaveError = null;
        var retried = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(failed);
        ShouldBeTheTestDay(retried, WhiteListFlatFileRefreshSource.Download);
        _requests.ShouldBe(2);
        ministry[Day].ShouldBe(MinistryArchive());
        _cold[Day].ShouldBe(await BinaryFileAsync());
    }

    [Fact]
    public async Task RefreshAsync_MinistryStore_KeepsTheArchiveUnchangedAndTheColdCacheTheBinaryFile()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        ministry[Day].ShouldBe(MinistryArchive());
        _cold[Day].ShouldBe(await BinaryFileAsync());
        ministry.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.OpenAsync));
    }

    [Fact]
    public async Task RefreshAsync_MinistryFormatAndMinistryStore_KeepsTheWholeArchiveInBoth()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        var sut = CreateSut(archiveFormat: new WhiteListFlatFileMinistryArchiveFormat(), ministryArchiveStore: ministry);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        ministry[Day].ShouldBe(MinistryArchive());
        _cold[Day].ShouldBe(MinistryArchive());
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOffWithMinistryStore_KeepsOnlyTheOriginal()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { MaxArchiveDays = 0 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Download);
        ministry.Days.ShouldBe([Day]);
        _cold.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_FormatEncodeFails_ReturnsTheErrorAndImportsNothing()
    {
        // Arrange
        var format = Substitute.For<IWhiteListFlatFileArchiveFormat>();
        format.EncodeAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<Stream>(new TestError("The format broke.")));
        var sut = CreateSut(archiveFormat: format);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        (await HotHasDayAsync()).ShouldBeFalse();
        _cold.Days.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_HotStoreGetDayFails_ReturnsTheErrorWithoutDownloading()
    {
        // Arrange
        var store = HotStore(hasDay: false);
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(new TestError("The hot store broke.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _requests.ShouldBe(0);
        _cold.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ImportFails_ReturnsTheErrorAndKeepsTheSavedArchive()
    {
        // Arrange
        var store = HotStore(hasDay: false);
        store.ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure(new TestError("Full.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _cold.Days.ShouldBe([Day]);
        await store.DidNotReceive().ListDaysAsync(Arg.Any<CancellationToken>());
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_NoDate_RefreshesTodayInWarsaw()
    {
        // Arrange: 23:30 UTC on 21.11 is 00:30 on 22.11 in Warsaw.
        var store = HotStore(hasDay: true);
        var clock = new FakeTimeProvider(new DateTimeOffset(2019, 11, 21, 23, 30, 0, TimeSpan.Zero));
        var sut = new WhiteListFlatFileRefresher(ClientAt(clock), store, _cold, timeProvider: clock);

        // Act
        var result = await sut.RefreshAsync(Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        await store.Received(1).GetDayAsync(D(22), Token);
    }

    // The limits a refresh applies after the import: the retention policy to the hot store, MaxArchiveDays and
    // MaxMinistryArchiveDays to the archive stores.
    [Fact]
    public async Task RefreshAsync_MaxMinistryArchiveDays_DeletesTheOldestOriginals()
    {
        // Arrange: the fake lists newest first; the oldest go first all the same.
        var ministry = new FakeArchiveStore();
        foreach (var day in new[] { D(18), D(19), D(20) })
            ministry.Add(day, [1]);
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { MaxMinistryArchiveDays = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        ministry.Days.ShouldBe([D(20), Day]);
        ministry.Deleted.ShouldBe([D(18), D(19)]);
        _cold.Deleted.ShouldBeEmpty();
        result.Value.DeletedDays.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_MaxArchiveDays_DeletesTheOldestArchives()
    {
        // Arrange
        foreach (var day in new[] { D(18), D(19), D(20) })
            _cold.Add(day, [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _cold.Days.ShouldBe([D(20), Day]);
        result.Value.DeletedDays.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_AtTheColdCacheLimit_DeletesNothing()
    {
        // Arrange
        _cold.Add(D(20), [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 2 });

        // Act
        await sut.RefreshAsync(Day, Token);

        // Assert
        _cold.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ArchivesNewerThanTheRefreshedDay_NeverDeletesTheRefreshedDay()
    {
        // Arrange
        _cold.Add(D(22), [1]);
        _cold.Add(D(23), [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 1 });

        // Act
        var result = await sut.RefreshAsync(new DateTime(2019, 11, 21, 9, 0, 0), Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _cold.Days.ShouldBe([Day]);
    }

    [Fact]
    public async Task RefreshAsync_ArchiveDeletedMeanwhile_CountsItAsDeleted()
    {
        // Arrange: another process deleted 18.11 after the list.
        foreach (var day in new[] { D(18), D(19), D(20) })
            _cold.Add(day, [1]);
        _cold.DeleteError = static day => day == D(18) ? new NotFoundError("Gone.") : null;
        var sut = CreateSut(options: new WhiteListFlatFileOptions { MaxArchiveDays = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _cold.Deleted.ShouldBe([D(19)]);
    }

    [Fact]
    public async Task RefreshAsync_ArchiveDeleteFails_ReturnsTheErrorAndKeepsTheImport()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        foreach (var day in new[] { D(18), D(19) })
            _cold.Add(day, [1]);
        _cold.DeleteError = static _ => new TestError("Refused.");
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { MaxArchiveDays = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the first failed delete ends the refresh; the ministry store isn't trimmed.
        ShouldFailWith<TestError>(result);
        (await HotHasDayAsync()).ShouldBeTrue();
        _cold.Calls.Count(call => call == nameof(IWhiteListFlatFileArchiveStore.DeleteDayAsync)).ShouldBe(1);
        ministry.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync));
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheListFails_ReturnsTheError()
    {
        // Arrange
        _cold.ListError = new TestError("The cold cache broke.");
        var sut = CreateSut(ministryArchiveStore: new FakeArchiveStore());

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_MinistryStoreListFails_ReturnsTheError()
    {
        // Arrange
        var sut = CreateSut(ministryArchiveStore: new FakeArchiveStore { ListError = new TestError("The ministry store broke.") });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
    }

    [Fact]
    public async Task RefreshAsync_DefaultPolicy_KeepsTheMaxStoreDaysNewestDays()
    {
        // Arrange
        var store = HotStore(hasDay: false, D(18), D(19), D(20), Day);
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { MaxStoreDays = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        DeletedDays(store).ShouldBe([D(19), D(18)], ignoreOrder: true);
        result.Value.DeletedDays.ShouldBe([D(19), D(18)], ignoreOrder: true);
    }

    [Fact]
    public async Task RefreshAsync_Policy_GetsTheListedDaysTheAddedDayAndTheReason()
    {
        // Arrange
        var policy = new RecordingPolicy();
        var store = HotStore(hasDay: false, D(20), Day);
        var sut = CreateSut(store, retentionPolicy: policy);

        // Act
        await sut.RefreshAsync(new DateTime(2019, 11, 21, 18, 0, 0, DateTimeKind.Local), Token);

        // Assert
        var context = policy.Contexts.ShouldHaveSingleItem();
        context.StoredDays.ShouldBe([D(20), Day]);
        context.AddedDay.ShouldBe(Day);
        context.AddedDay!.Value.Kind.ShouldBe(DateTimeKind.Unspecified);
        context.Reason.ShouldBe(WhiteListFlatFileRetentionReason.Refresh);
    }

    [Fact]
    public async Task RefreshAsync_PolicySelection_DeletesOnlyOtherStoredDaysOnceEach()
    {
        // Arrange: the added day, a day twice (once with a time), a day the store doesn't list, and a stored day.
        var policy = new RecordingPolicy(static _ => [Day, D(19, 8), D(19), D(25), D(18)]);
        var store = HotStore(hasDay: false, D(18), D(19), D(20), Day);
        var sut = CreateSut(store, retentionPolicy: policy);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        DeletedDays(store).ShouldBe([D(19), D(18)]);
        result.Value.DeletedDays.ShouldBe([D(19), D(18)]);
        result.Value.DeletedDays.ShouldAllBe(day => day.Kind == DateTimeKind.Unspecified);
    }

    [Fact]
    public async Task RefreshAsync_PolicyReturnsNull_ThrowsAfterTheImport()
    {
        // Arrange
        var store = HotStore(hasDay: false, Day);
        var sut = CreateSut(store, retentionPolicy: new RecordingPolicy(static _ => null));

        // Act & Assert
        (await Should.ThrowAsync<InvalidOperationException>(() => sut.RefreshAsync(Day, Token))).Message.ShouldContain("returned null");
        await store.Received(1).ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RefreshAsync_HotDayDeletedMeanwhile_CountsItAsDeleted()
    {
        // Arrange
        var store = HotStore(hasDay: false, D(19), D(20), Day);
        store.DeleteDayAsync(D(19), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure(new NotFoundError("Gone.")));
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { MaxStoreDays = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        DeletedDays(store).ShouldBe([D(20), D(19)], ignoreOrder: true);
        result.Value.DeletedDays.ShouldBe([D(20), D(19)], ignoreOrder: true);
    }

    [Fact]
    public async Task RefreshAsync_HotDeleteFails_ReturnsTheErrorAndSkipsTheArchiveStores()
    {
        // Arrange
        var store = HotStore(hasDay: false, D(20), Day);
        store.DeleteDayAsync(D(20), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure(new TestError("Refused.")));
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { MaxStoreDays = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync));
    }

    [Fact]
    public async Task RefreshAsync_HotListFails_ReturnsTheError()
    {
        // Arrange
        var store = HotStore(hasDay: false);
        store.ListDaysAsync(Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<IReadOnlyList<DateTime>>(new TestError("Broke.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
    }

    [Fact]
    public async Task RefreshAsync_ArchiveAndPreviousDamagedWithAnOriginal_RestoresTheOriginalAndReplacesTheArchive()
    {
        // Arrange: the download fails (today's day isn't published), and the previous archive is damaged too (#628).
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, await HeaderDamagedBinaryFileAsync());
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the original's encoding replaces the damaged archive; the ministry archive store is only read (and trimmed).
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        _cold[Day].ShouldBe(await BinaryFileAsync());
        _cold.Previous(Day).ShouldBe(damaged);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync)]);
        ministry[Day].ShouldBe(MinistryArchive());
        (await HotHasDayAsync()).ShouldBeTrue();
        _work.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ArchiveDamagedWithAnOriginalAndKeepPrevious_RestoresTheOriginalAndWritesNoStore()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive);
        _requests.ShouldBe(0);
        _cold[Day].ShouldBe(damaged);
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ReplaceAsync));
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.SaveAsync));
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.OpenAsync), nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync)]);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_ArchiveOfAnExpiredDayDamagedWithAnOriginal_RestoresTheOriginalBeforeTheLastResort()
    {
        // Arrange: #553's last resort would import the day with its damaged block; the checked original comes first.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSutWith(MinistryStoreWithTheOriginal());

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.MinistryArchive, replacedDamagedArchive: true);
        _cold[Day].ShouldBe(await BinaryFileAsync());
    }

    [Fact]
    public async Task RefreshAsync_ArchiveOfAnExpiredDayDamagedWithoutAnOriginal_ImportsTheDayWithItsDamagedBlocks()
    {
        // Arrange: the ministry archive store doesn't have the day, so the step is skipped.
        _cold.Add(Day, await DamagedBinaryFileAsync());
        var sut = ExpiredSutWith(new FakeArchiveStore());

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive, damagedBlockCount: 1);
    }

    [Fact]
    public async Task RefreshAsync_ValidPreviousAndAnOriginal_RestoresThePreviousWithoutOpeningTheOriginal()
    {
        // Arrange
        _cold.Add(Day, await DamagedBinaryFileAsync());
        _cold.AddPrevious(Day, await BinaryFileAsync());
        var ministry = MinistryStoreWithTheOriginal();
        var sut = CreateSut(ministryArchiveStore: ministry, options: KeepPrevious);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the refresh only lists the originals, for their limit.
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.PreviousArchive);
        ministry.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.ListDaysAsync)]);
    }

    [Fact]
    public async Task RefreshAsync_ArchiveAndPreviousDamagedAndTheOriginalDamaged_ReturnsTheDamageFirstAndTheOriginalsErrorLast()
    {
        // Arrange
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        _cold.AddPrevious(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        var ministry = new FakeArchiveStore();
        ministry.Add(Day, ArchiveFixtures.Bytes("checksum-wrong.7z"));
        var sut = CreateSut(ministryArchiveStore: ministry);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the archive's damage, the download's failure, the previous archive's error, then the original's.
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileBlockDamagedError), typeof(WhiteListFlatFileNotPublishedError),
            typeof(SerializationError), typeof(WhiteListFlatFileChecksumMismatchError)]);
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeFalse();
    }
}
