using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// The limits a refresh applies after the import: the retention policy to the hot store, ColdCacheMaxFiles and MinistryArchiveMaxFiles to
// the archive stores.
public sealed partial class WhiteListFlatFileRefresherTest
{
    [Fact]
    public async Task RefreshAsync_MinistryArchiveMaxFiles_DeletesTheOldestOriginals()
    {
        // Arrange: the fake lists newest first; the oldest go first all the same.
        var ministry = new FakeArchiveStore();
        foreach (var day in new[] { D(18), D(19), D(20) })
            ministry.Add(day, [1]);
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { MinistryArchiveMaxFiles = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        ministry.Days.ShouldBe([D(20), Day]);
        ministry.Deleted.ShouldBe([D(18), D(19)]);
        _cold.Deleted.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ColdCacheMaxFiles_DeletesTheOldestArchives()
    {
        // Arrange
        foreach (var day in new[] { D(18), D(19), D(20) })
            _cold.Add(day, [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _cold.Days.ShouldBe([D(20), Day]);
    }

    [Fact]
    public async Task RefreshAsync_AtTheColdCacheLimit_DeletesNothing()
    {
        // Arrange
        _cold.Add(D(20), [1]);
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 2 });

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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 1 });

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
        var sut = CreateSut(options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 2 });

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
        var sut = CreateSut(ministryArchiveStore: ministry, options: new WhiteListFlatFileOptions { ColdCacheMaxFiles = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert: the first failed delete ends the refresh; the ministry store isn't trimmed.
        ShouldFailWith<TestError>(result);
        (await HotHasDayAsync()).ShouldBeTrue();
        _cold.Calls.Count(call => call == nameof(IWhiteListFlatFileArchiveStore.DeleteAsync)).ShouldBe(1);
        ministry.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ListAsync));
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
    public async Task RefreshAsync_DefaultPolicy_KeepsTheHotCacheMaxDaysNewestDays()
    {
        // Arrange
        var store = HotStore(hasDay: false, D(18), D(19), D(20), Day);
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { HotCacheMaxDays = 2 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        DeletedDays(store).ShouldBe([D(19), D(18)], ignoreOrder: true);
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
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { HotCacheMaxDays = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        DeletedDays(store).ShouldBe([D(20), D(19)], ignoreOrder: true);
    }

    [Fact]
    public async Task RefreshAsync_HotDeleteFails_ReturnsTheErrorAndSkipsTheArchiveStores()
    {
        // Arrange
        var store = HotStore(hasDay: false, D(20), Day);
        store.DeleteDayAsync(D(20), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure(new TestError("Refused.")));
        var sut = CreateSut(store, options: new WhiteListFlatFileOptions { HotCacheMaxDays = 1 });

        // Act
        var result = await sut.RefreshAsync(Day, Token);

        // Assert
        ShouldFailWith<TestError>(result);
        _cold.Calls.ShouldNotContain(nameof(IWhiteListFlatFileArchiveStore.ListAsync));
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
}
