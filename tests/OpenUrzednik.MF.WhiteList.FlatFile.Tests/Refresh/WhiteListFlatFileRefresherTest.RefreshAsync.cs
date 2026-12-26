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
        ShouldBeTheTestDay(result);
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
        result.Value.Date.ShouldBe(Day);
        _requests.ShouldBe(0);
        _cold.Calls.ShouldBe([nameof(IWhiteListFlatFileArchiveStore.ListAsync)]);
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
        ShouldBeTheTestDay(result);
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
        ShouldBeTheTestDay(result);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheArchiveUnknown_ReturnsTheErrorWithoutDownloading()
    {
        // Arrange
        _cold.Add(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var sut = CreateSut();

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<SerializationError>(result);
        _requests.ShouldBe(0);
        (await HotHasDayAsync()).ShouldBeFalse();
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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result);
        _requests.ShouldBe(1);
        _cold.Calls.ShouldBeEmpty();
        (await HotHasDayAsync()).ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOffWithoutArchiveStore_DownloadsAndImports()
    {
        // Arrange
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 }, withoutArchiveStore: true);

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result);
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
        ShouldBeTheTestDay(retried);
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
        ShouldBeTheTestDay(result);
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
        ShouldBeTheTestDay(result);
        ministry[Day].ShouldBe(MinistryArchive());
        _cold[Day].ShouldBe(MinistryArchive());
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheOffWithMinistryStore_KeepsOnlyTheOriginal()
    {
        // Arrange
        var ministry = new FakeArchiveStore();
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result);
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
}
