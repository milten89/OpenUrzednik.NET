using System.Net;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileRepairServiceTest
{
    [Fact]
    public async Task ExecuteAsync_DayReported_RepairsItAtOnce()
    {
        // Arrange
        await StartAsync();

        // Act
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Assert
        repair.Date.ShouldBe(Day);
        repair.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        Refresher.Calls.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_DayReportedAgainWhileRepaired_RepairsItOnce()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Act: the other day's repair comes next, so the day's second report queued nothing.
        _store.Report(Day);
        _store.Report(OtherDay);
        repair.Succeed();
        var next = await NextRepairAsync();
        next.Succeed();
        await NextEntryAsync();
        await NextEntryAsync();

        // Assert
        next.Date.ShouldBe(OtherDay);
        Refresher.Repairs.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_DayReportedAgainWhileWaitingForARetry_KeepsTheRetrysTime()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var wait = await FailNextAsync(new TestError("not now"));

        // Act: the other day's report wakes the service up; the reported day stays at its time and its attempt.
        _store.Report(Day);
        _store.Report(OtherDay);
        (await NextRepairAsync()).Succeed();
        var waitAgain = await NextTimerAsync();
        var repairsBeforeTheTime = Refresher.Repairs.Count;
        Clock.Advance(waitAgain);
        var retry = await NextRepairAsync();

        // Assert
        waitAgain.ShouldBe(wait);
        repairsBeforeTheTime.ShouldBe(0);
        retry.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_DayReportedAgainAfterItsRepair_RepairsItAgain()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        (await NextRepairAsync()).Succeed();
        await NextEntryAsync();

        // Act
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Assert
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_SeveralDaysReported_RepairsOneAtATimeInTheirOrder()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var first = await NextRepairAsync();

        // Act
        _store.Report(OtherDay);
        _store.Report(OtherDay.AddDays(-1));
        var repairsDuringTheFirst = Refresher.Repairs.Count;
        first.Succeed();
        var second = await NextRepairAsync();
        second.Succeed();
        var third = await NextRepairAsync();

        // Assert
        repairsDuringTheFirst.ShouldBe(0);
        second.Date.ShouldBe(OtherDay);
        third.Date.ShouldBe(OtherDay.AddDays(-1));
    }

    [Fact]
    public async Task ExecuteAsync_OneDayWaitsForARetry_RepairsAnotherMeanwhile()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        await FailNextAsync(new TestError("not now"));

        // Act
        _store.Report(OtherDay);
        var other = await NextRepairAsync();

        // Assert
        other.Date.ShouldBe(OtherDay);
    }

    [Fact]
    public async Task ExecuteAsync_TwoDaysWaitForARetry_TriesTheEarlierFirst()
    {
        // Arrange: the first day asks for a longer wait than the second one's delay.
        await StartAsync();
        _store.Report(Day);
        await FailNextAsync(RateLimited(TimeSpan.FromMinutes(30)));
        _store.Report(OtherDay);
        var wait = await FailNextAsync(new TestError("not now"));

        // Act
        Clock.Advance(wait);
        var second = await NextRepairAsync();
        second.Succeed();
        var rest = await NextTimerAsync();
        Clock.Advance(rest);
        var first = await NextRepairAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
        second.Date.ShouldBe(OtherDay);
        rest.ShouldBe(TimeSpan.FromMinutes(25));
        first.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_FailedAttempts_DoubleTheDelayUpToTheMaximum()
    {
        // Arrange
        await StartAsync(options => options.MaxRetryDelay = TimeSpan.FromMinutes(15));
        _store.Report(Day);
        var waits = new List<TimeSpan>();

        // Act
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var wait = await FailNextAsync(new TestError("not now"));
            waits.Add(wait);
            Clock.Advance(wait);
        }

        var repair = await NextRepairAsync();

        // Assert
        waits.ShouldBe([TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15)]);
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_LongDelay_ReadsTheClockEveryHour()
    {
        // Arrange
        await StartAsync(options => options.RetryDelay = options.MaxRetryDelay = new TimeSpan(2, 30, 0));
        _store.Report(Day);

        // Act
        var steps = new List<TimeSpan> { await FailNextAsync(new TestError("not now")) };
        Clock.Advance(steps[0]);
        for (var step = 1; step < 3; step++)
        {
            steps.Add(await NextTimerAsync());
            Clock.Advance(steps[step]);
        }

        var repair = await NextRepairAsync();

        // Assert
        steps.ShouldBe([TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromMinutes(30)]);
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_RateLimited_WaitsForRetryAfter()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);

        // Act
        var wait = await FailNextAsync(RateLimited(TimeSpan.FromMinutes(40)));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(40));
    }

    [Fact]
    public async Task ExecuteAsync_DamagedArchiveAndRateLimitedDownload_WaitsForRetryAfter()
    {
        // Arrange: the archive's damage comes first, then the download's error.
        await StartAsync();
        _store.Report(Day);

        // Act
        (await NextRepairAsync()).Fail(new WhiteListFlatFileBlockDamagedError("A block is damaged.", 4096), RateLimited(TimeSpan.FromMinutes(40)));
        var wait = await NextTimerAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(40));
    }

    [Fact]
    public async Task ExecuteAsync_RetryPastTheNextDaysRefreshTime_WaitsOnlyUntilIt()
    {
        // Arrange: 23:30 on 2019-11-21 in Warsaw; the next day's refresh is at 00:05.
        await StartAsync(now: new DateTimeOffset(2019, 11, 21, 22, 30, 0, TimeSpan.Zero));
        _store.Report(Day);

        // Act
        var wait = await FailNextAsync(RateLimited(TimeSpan.FromDays(400)));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(35));
    }

    [Fact]
    public async Task ExecuteAsync_LastAttemptFails_ForgetsTheDayUntilItIsReportedAgain()
    {
        // Arrange
        await StartAsync(options => options.MaxRefreshAttempts = 2);
        _store.Report(Day);
        Clock.Advance(await FailNextAsync(new TestError("not now")));
        (await NextRepairAsync()).Fail(new TestError("not now"));
        for (var entry = 0; entry < 3; entry++)
            await NextEntryAsync();

        // Act: the attempts start from the first one again.
        _store.Report(Day);
        var wait = await FailNextAsync(new TestError("not now"));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExecuteAsync_DayGoneAtTheFirstAttempt_DropsItQuietly()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        _store.Report(OtherDay);

        // Act: the other day's repair comes next, and its entry is the only one.
        (await NextRepairAsync()).Fail(new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the day.", Day));
        var next = await NextRepairAsync();
        next.Succeed();
        var entry = await NextEntryAsync();

        // Assert
        next.Date.ShouldBe(OtherDay);
        entry.Values["date"].ShouldBe("2019-11-18");
        Logger.Entries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ExecuteAsync_DayGoneAfterAFailedAttempt_EndsItsRepairUntilItIsReportedAgain()
    {
        // Arrange: the failed attempt may have lost the day.
        await StartAsync();
        _store.Report(Day);
        Clock.Advance(await FailNextAsync(new TestError("not now")));
        (await NextRepairAsync()).Fail(new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the day.", Day));
        for (var entry = 0; entry < 2; entry++)
            await NextEntryAsync();

        // Act: the attempts start from the first one again.
        _store.Report(Day);
        var wait = await FailNextAsync(new TestError("not now"));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExecuteAsync_DayNoArchiveHasAndTheMinistryNoLongerKeeps_TriesAgain()
    {
        // Arrange: the ministry's 404 is a NotFoundError too, but the hot store still has the damaged day.
        await StartAsync();
        _store.Report(Day);

        // Act
        var wait = await FailNextAsync(new WhiteListFlatFileExpiredError("The ministry keeps a file for 30 days.", HttpStatusCode.NotFound, Day));
        var entry = await NextEntryAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
        entry.EventId.Id.ShouldBe(2013);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task ExecuteAsync_FileSystemFailure_RetriesAfterTheDelay(Type exceptionType)
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);

        // Act
        (await NextRepairAsync()).Throw((Exception)Activator.CreateInstance(exceptionType, "The disk is full.")!);
        var wait = await NextTimerAsync();
        Clock.Advance(wait);
        var retry = await NextRepairAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
        retry.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_OtherException_EndsTheServiceWithIt()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var exception = new InvalidOperationException("A store failed.");

        // Act
        (await NextRepairAsync()).Throw(exception);
        var thrown = await Should.ThrowAsync<InvalidOperationException>(Service.ExecuteTask!);

        // Assert
        thrown.ShouldBeSameAs(exception);
    }

    [Fact]
    public async Task ExecuteAsync_CancellationNotFromTheHost_EndsTheServiceCancelled()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);

        // Act
        (await NextRepairAsync()).Throw(new OperationCanceledException("Another token was cancelled."));
        await Should.ThrowAsync<OperationCanceledException>(Service.ExecuteTask!);

        // Assert
        Service.ExecuteTask!.IsCanceled.ShouldBeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_StoppedWhileRepairing_CancelsTheRepairAndEndsQuietly()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Act
        await Service.StopAsync(Token);

        // Assert
        repair.CancellationToken.IsCancellationRequested.ShouldBeTrue();
        Service.ExecuteTask!.Status.ShouldBe(TaskStatus.RanToCompletion);
        Logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_StoppedWhileWaitingForARetry_EndsQuietly()
    {
        // Arrange
        await StartAsync();
        _store.Report(Day);
        await FailNextAsync(new TestError("not now"));

        // Act
        await Service.StopAsync(Token);

        // Assert
        Service.ExecuteTask!.Status.ShouldBe(TaskStatus.RanToCompletion);
        Refresher.Repairs.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_ReportedDuringTheDailyRefresh_RepairsOnceItEnds()
    {
        // Arrange: the setup's refresh holds the gate. That no repair starts before it ends is tested where the service's own timing
        // doesn't matter: RunAsync_AnotherCallInProgress_StartsAfterIt and the registration's tests of the shared gate.
        await StartAsync();
        var refresh = _harness.Setup.RunAsync(static (refresher, day, token) => refresher.RefreshAsync(day, token), new DateOnly(2019, 11, 21), Token);
        var call = await _harness.TakeAsync(Refresher.Calls);

        // Act
        _store.Report(Day);
        _store.Report(OtherDay);
        call.Succeed();
        await refresh;
        var repair = await NextRepairAsync();

        // Assert
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_Key_RepairsThroughTheKeysStoreAndRefresher()
    {
        // Arrange
        await StartAsync(serviceKey: "tenant");

        // Act
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Assert
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_DefaultSetupOnAContainerWithoutKeyedServices_RepairsThroughTheUnkeyedServices()
    {
        // Arrange: a container that can't resolve by key fails any keyed lookup, even one for a null key.
        await StartAsync(scopeFactory: new UnkeyedScopeFactory(Refresher, _store));

        // Act
        _store.Report(Day);
        var repair = await NextRepairAsync();

        // Assert
        repair.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_EachAttempt_ResolvesTheRefresherInAScopeItDisposes()
    {
        // Arrange
        var disposals = 0;
        await StartAsync(configureServices: services => services.AddScoped<IWhiteListFlatFileRefresher>(
            _ => new DisposableRefresher(Refresher, () => Interlocked.Increment(ref disposals))));
        _store.Report(Day);

        // Act
        var repair = await NextRepairAsync();
        var disposalsDuringTheAttempt = Volatile.Read(ref disposals);
        repair.Fail(new TestError("not now"));
        await NextTimerAsync();

        // Assert
        disposalsDuringTheAttempt.ShouldBe(0);
        Volatile.Read(ref disposals).ShouldBe(1);
    }

    private static WhiteListFlatFileRateLimitExceededError RateLimited(TimeSpan? retryAfter)
        => new("Too many requests.", retryAfter, HttpStatusCode.TooManyRequests, retryAfterEstimated: false);
}
