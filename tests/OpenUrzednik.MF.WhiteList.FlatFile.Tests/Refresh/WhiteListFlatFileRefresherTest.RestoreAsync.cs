using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 });

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldBeTheTestDay(result, WhiteListFlatFileRefreshSource.Archive);
    }

    [Fact]
    public async Task RestoreAsync_DamagedArchiveWithoutPrevious_ReturnsTheChecksumMismatch()
    {
        // Arrange: nothing replaces the damaged archive.
        var bytes = await BinaryFileAsync();
        bytes[BinaryDayFormat.HeaderLength] ^= 0xFF;
        _cold.Add(Day, bytes);
        var sut = CreateSut(options: KeepPrevious);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMismatchError>(result);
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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 });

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
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayWithoutPrevious_ReturnsTheDamageFirst()
    {
        // Arrange: 40 days later the ministry no longer has the day, so its download fails with a NotFoundError.
        var damaged = await DamagedBinaryFileAsync();
        _cold.Add(Day, damaged);
        Respond = static () => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        var clock = new FakeTimeProvider(Now.AddDays(40));
        var sut = new WhiteListFlatFileRefresher(ClientAt(clock), _hot, _cold, timeProvider: clock);

        // Act
        var result = await sut.RestoreAsync(Day, Token);

        // Assert: the first error says the stored archive is damaged, not that the store lacks the day.
        result.Errors.Select(e => e.GetType()).ShouldBe([typeof(WhiteListFlatFileChecksumMismatchError), typeof(WhiteListFlatFileExpiredError)]);
        result.Errors[0].ShouldNotBeAssignableTo<NotFoundError>();
        _cold[Day].ShouldBe(damaged);
        (await HotHasDayAsync()).ShouldBeFalse();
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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 0 }, withoutArchiveStore: true);

        // Act & Assert
        Should.Throw<InvalidOperationException>(() => { _ = sut.RestoreAsync(Day, Token); }).Message.ShouldBe("The refresher has no archive store to restore from.");
    }
}
