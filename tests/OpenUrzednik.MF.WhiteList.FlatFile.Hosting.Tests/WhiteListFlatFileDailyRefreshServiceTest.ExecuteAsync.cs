using System.Net;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileDailyRefreshServiceTest
{
    [Fact]
    public async Task ExecuteAsync_StartedAfterTheRefreshTime_RefreshesTodayAtOnce()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        var call = await NextCallAsync();

        // Assert
        call.Date.ShouldBe(Day);
        call.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        Clock.Timers.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_StartedBeforeTheRefreshTime_WaitsUntilIt()
    {
        // Arrange: 00:00 on 2019-11-21 in Warsaw.
        await StartAsync(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero));
        var wait = await NextTimerAsync();

        // Act
        Clock.Advance(wait - TimeSpan.FromTicks(1));
        var callsBeforeTheTime = Refresher.Calls.Count;
        Clock.Advance(TimeSpan.FromTicks(1));
        var call = await NextCallAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
        callsBeforeTheTime.ShouldBe(0);
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_ConfiguredRefreshTime_WaitsUntilItInWarsawTime()
    {
        // Arrange: 00:00 on 2019-11-21 in Warsaw.
        await StartAsync(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero), options => options.RefreshTime = new TimeSpan(6, 30, 0));

        // Act
        var steps = await WaitOutAsync(new TimeSpan(6, 30, 0));
        var call = await NextCallAsync();

        // Assert
        steps.ShouldBe(HourSteps(6, TimeSpan.FromMinutes(30)));
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_StartedWithinAMillisecondOfTheRefreshTime_WaitsAWholeMillisecond()
    {
        // Arrange: half a millisecond before 00:05 in Warsaw; a timer counts whole milliseconds.
        await StartAsync(new DateTimeOffset(2019, 11, 20, 23, 5, 0, TimeSpan.Zero) - TimeSpan.FromTicks(5000));

        // Act
        var wait = await NextTimerAsync();
        Clock.Advance(wait);
        var call = await NextCallAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMilliseconds(1));
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_TimerFiresEarly_WaitsForTheRest()
    {
        // Arrange: 00:00 in Warsaw; the first timer fires after a minute instead of five.
        await StartAsync(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero), shortenTimers: static _ => TimeSpan.FromMinutes(1));
        var first = await NextTimerAsync();

        // Act
        Clock.ShortenTimers = null;
        Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await NextTimerAsync();
        Clock.Advance(second);
        var call = await NextCallAsync();

        // Assert
        first.ShouldBe(TimeSpan.FromMinutes(5));
        second.ShouldBe(TimeSpan.FromMinutes(4));
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_Success_WaitsForTheNextDaysRefreshTime()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Succeed();
        var steps = await WaitOutAsync(new TimeSpan(12, 5, 0), shortBy: TimeSpan.FromTicks(1));
        var callsBeforeTheTime = Refresher.Calls.Count;
        Clock.Advance(TimeSpan.FromTicks(1));
        var call = await NextCallAsync();

        // Assert: 00:05 on 2019-11-22 in Warsaw, reached an hour at a time.
        steps.ShouldBe(HourSteps(12, TimeSpan.FromMinutes(5)));
        callsBeforeTheTime.ShouldBe(0);
        call.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_FailedAttempts_DoubleTheDelayUpToTheMaximum()
    {
        // Arrange: a maximum below the hour each wait is capped at, so a maximum not applied shows as a longer timer.
        await StartAsync(Noon, options => options.MaxRetryDelay = TimeSpan.FromMinutes(30));
        var waits = new List<TimeSpan>();

        // Act
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            var wait = await FailNextAsync(new TestError("not yet"));
            waits.Add(wait);
            Clock.Advance(wait);
        }

        var call = await NextCallAsync();

        // Assert
        waits.ShouldBe([TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(30),
            TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30)]);
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_ConfiguredRetryDelays_AreUsed()
    {
        // Arrange
        await StartAsync(Noon, options =>
        {
            options.RetryDelay = TimeSpan.FromMinutes(2);
            options.MaxRetryDelay = TimeSpan.FromMinutes(3);
        });

        // Act
        var first = await FailNextAsync(new TestError("not yet"));
        Clock.Advance(first);
        var second = await FailNextAsync(new TestError("not yet"));

        // Assert
        first.ShouldBe(TimeSpan.FromMinutes(2));
        second.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Fact]
    public async Task ExecuteAsync_LastAttemptFails_WaitsForTheNextDayAndStartsItsAttemptsAnew()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 2);
        var first = await FailNextAsync(new TestError("not yet"));
        Clock.Advance(first);

        // Act
        (await NextCallAsync()).Fail(new TestError("not yet"));
        var afterLast = await WaitOutAsync(TimeSpan.FromHours(12));
        var nextDay = await NextCallAsync();
        nextDay.Fail(new TestError("not yet"));
        var afterNextDaysFirst = await NextTimerAsync();

        // Assert: from 12:05 to 00:05 the next day; that day's first failure waits the first delay again.
        first.ShouldBe(TimeSpan.FromMinutes(5));
        afterLast.ShouldBe(HourSteps(12));
        nextDay.Date.ShouldBe(Day.AddDays(1));
        afterNextDaysFirst.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExecuteAsync_OneAttemptADay_WaitsForTheNextDayAfterTheFirstFailure()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 1);

        // Act
        (await NextCallAsync()).Fail(new TestError("not yet"));
        var steps = await WaitOutAsync(new TimeSpan(12, 5, 0));
        var call = await NextCallAsync();

        // Assert
        steps.ShouldBe(HourSteps(12, TimeSpan.FromMinutes(5)));
        call.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_RateLimitLongerThanTheDelay_WaitsForRetryAfter()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        var wait = await FailNextAsync(RateLimited(TimeSpan.FromMinutes(30)));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public async Task ExecuteAsync_DamagedArchiveAndRateLimitedDownload_WaitsForRetryAfter()
    {
        // Arrange: the archive's damage comes first, then the error of the download that should have replaced it.
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Fail(new WhiteListFlatFileBlockDamagedError("A block is damaged.", 4096), RateLimited(TimeSpan.FromMinutes(40)));
        var wait = await NextTimerAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(40));
    }

    [Fact]
    public async Task ExecuteAsync_RateLimitShorterThanTheDelay_WaitsForTheDelay()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        var wait = await FailNextAsync(RateLimited(TimeSpan.FromMinutes(1)));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExecuteAsync_RateLimitWithoutRetryAfter_WaitsForTheDelay()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        var wait = await FailNextAsync(RateLimited(retryAfter: null));

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExecuteAsync_RetryAfterPastTheNextDaysRefreshTime_WaitsOnlyUntilIt()
    {
        // Arrange: 23:00 on 2019-11-21 in Warsaw.
        await StartAsync(new DateTimeOffset(2019, 11, 21, 22, 0, 0, TimeSpan.Zero));

        // Act
        (await NextCallAsync()).Fail(RateLimited(TimeSpan.FromDays(400)));
        var steps = await WaitOutAsync(new TimeSpan(1, 5, 0));
        var call = await NextCallAsync();

        // Assert
        steps.ShouldBe(HourSteps(1, TimeSpan.FromMinutes(5)));
        call.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_RetryDelayPastTheNextDaysRefreshTime_WaitsOnlyUntilIt()
    {
        // Arrange: 23:00 on 2019-11-21 in Warsaw, with a two-hour delay.
        await StartAsync(new DateTimeOffset(2019, 11, 21, 22, 0, 0, TimeSpan.Zero), options =>
        {
            options.RetryDelay = TimeSpan.FromHours(2);
            options.MaxRetryDelay = TimeSpan.FromHours(2);
        });

        // Act
        (await NextCallAsync()).Fail(new TestError("not yet"));
        var steps = await WaitOutAsync(new TimeSpan(1, 5, 0));
        var call = await NextCallAsync();

        // Assert: until 00:05 on 2019-11-22.
        steps.ShouldBe(HourSteps(1, TimeSpan.FromMinutes(5)));
        call.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_AttemptSpanningMidnight_RefreshesTheNewDateAtOnce()
    {
        // Arrange: 23:59 on 2019-11-21 in Warsaw; the attempt fails after 00:05.
        await StartAsync(new DateTimeOffset(2019, 11, 21, 22, 59, 0, TimeSpan.Zero));
        var first = await NextCallAsync();
        Clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        first.Fail(new TestError("not yet"));
        var second = await NextCallAsync();

        // Assert
        first.Date.ShouldBe(Day);
        second.Date.ShouldBe(Day.AddDays(1));
        Clock.Timers.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteAsync_SuccessSpanningMidnight_RefreshesTheNewDateAtOnce()
    {
        // Arrange: 23:59 on 2019-11-21 in Warsaw; the attempt succeeds after 00:05.
        await StartAsync(new DateTimeOffset(2019, 11, 21, 22, 59, 0, TimeSpan.Zero));
        var first = await NextCallAsync();
        Clock.Advance(TimeSpan.FromMinutes(10));

        // Act
        first.Succeed();
        var second = await NextCallAsync();

        // Assert
        second.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_AttemptEndingAfterMidnightBeforeTheRefreshTime_WaitsForTheNewDatesRefreshTime()
    {
        // Arrange: 23:59 on 2019-11-21 in Warsaw; the attempt fails at 00:01.
        await StartAsync(new DateTimeOffset(2019, 11, 21, 22, 59, 0, TimeSpan.Zero));
        var first = await NextCallAsync();
        Clock.Advance(TimeSpan.FromMinutes(2));

        // Act
        first.Fail(new TestError("not yet"));
        var wait = await NextTimerAsync();
        Clock.Advance(wait);
        var second = await NextCallAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(4));
        second.Date.ShouldBe(Day.AddDays(1));
    }

    [Theory]
    [InlineData(2027, 3, 28, 1, 23)] // Daylight saving time starts on 2027-03-28: the day has 23 hours.
    [InlineData(2027, 10, 31, 2, 25)] // It ends on 2027-10-31: the day has 25 hours.
    public async Task ExecuteAsync_DaylightSavingTimeChange_WaitsTheRealDurationToTheNextRefreshTime(int year, int month, int day, int offsetHours,
        int hours)
    {
        // Arrange: 00:05 in Warsaw on the day of the change, its refresh time.
        await StartAsync(new DateTimeOffset(year, month, day, 0, 5, 0, TimeSpan.FromHours(offsetHours)));
        (await NextCallAsync()).Succeed();

        // Act
        var steps = await WaitOutAsync(TimeSpan.FromHours(hours));
        var call = await NextCallAsync();

        // Assert
        steps.ShouldBe(HourSteps(hours));
        call.Date.ShouldBe(new DateTime(year, month, day).AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_RefreshTimeTheClocksSkip_RunsAnHourLater()
    {
        // Arrange: 00:00 on 2027-03-28 in Warsaw (CET); 02:30 doesn't exist that day.
        await StartAsync(new DateTimeOffset(2027, 3, 27, 23, 0, 0, TimeSpan.Zero), options => options.RefreshTime = new TimeSpan(2, 30, 0));

        // Act
        var steps = await WaitOutAsync(new TimeSpan(2, 30, 0));
        var call = await NextCallAsync();

        // Assert: 03:30 CEST, 01:30 UTC.
        steps.ShouldBe(HourSteps(2, TimeSpan.FromMinutes(30)));
        call.Date.ShouldBe(new DateTime(2027, 3, 28));
    }

    [Fact]
    public async Task ExecuteAsync_RefreshTimeTheClocksRepeat_RunsAtItsSecondOccurrence()
    {
        // Arrange: 00:00 on 2027-10-31 in Warsaw (CEST); 02:30 comes twice that day.
        await StartAsync(new DateTimeOffset(2027, 10, 30, 22, 0, 0, TimeSpan.Zero), options => options.RefreshTime = new TimeSpan(2, 30, 0));

        // Act
        var steps = await WaitOutAsync(new TimeSpan(3, 30, 0));
        var call = await NextCallAsync();

        // Assert: 02:30 CET, 01:30 UTC.
        steps.ShouldBe(HourSteps(3, TimeSpan.FromMinutes(30)));
        call.Date.ShouldBe(new DateTime(2027, 10, 31));
    }

    [Fact]
    public async Task ExecuteAsync_ClockSetBackMoreThanFiftyDays_RefreshesTheNewDateAtItsRefreshTime()
    {
        // Arrange: waiting from 12:00 on 2019-11-21 for 00:05 the next day, an hour at a time.
        await StartAsync(Noon);
        (await NextCallAsync()).Succeed();
        var beforeTheChange = await NextTimerAsync();

        // Act: the clock is set back to 23:00 on 2019-09-21 (CEST), more than 60 days earlier; the hour's timer ends at 00:00 on 2019-09-22.
        Clock.AdjustTime(new DateTimeOffset(2019, 9, 21, 21, 0, 0, TimeSpan.Zero));
        Clock.Advance(beforeTheChange);
        var afterTheChange = await WaitOutAsync(TimeSpan.FromMinutes(5));
        var call = await NextCallAsync();

        // Assert
        beforeTheChange.ShouldBe(TimeSpan.FromHours(1));
        afterTheChange.ShouldBe([TimeSpan.FromMinutes(5)]);
        call.Date.ShouldBe(new DateTime(2019, 9, 22));
    }

    [Fact]
    public async Task ExecuteAsync_ClockSetForwardPastTheRefreshTime_RefreshesAtTheNextWakeUp()
    {
        // Arrange: waiting from 12:00 on 2019-11-21 for 00:05 the next day, an hour at a time.
        await StartAsync(Noon);
        (await NextCallAsync()).Succeed();
        var beforeTheChange = await NextTimerAsync();

        // Act: the clock is set forward to 05:00 on 2019-11-22; the hour's timer ends at 06:00, past the refresh time.
        Clock.AdjustTime(new DateTimeOffset(2019, 11, 22, 4, 0, 0, TimeSpan.Zero));
        Clock.Advance(beforeTheChange);
        var call = await NextCallAsync();

        // Assert
        beforeTheChange.ShouldBe(TimeSpan.FromHours(1));
        call.Date.ShouldBe(Day.AddDays(1));
        Clock.Timers.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task ExecuteAsync_FileSystemFailure_RetriesAfterTheDelay(Type exceptionType)
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Throw((Exception)Activator.CreateInstance(exceptionType, "The disk is full.")!);
        var wait = await NextTimerAsync();
        Clock.Advance(wait);
        var call = await NextCallAsync();

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(5));
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_FileSystemFailureOnTheLastAttempt_WaitsForTheNextDay()
    {
        // Arrange
        await StartAsync(Noon, options => options.MaxRefreshAttempts = 1);

        // Act
        (await NextCallAsync()).Throw(new IOException("The disk is full."));
        var steps = await WaitOutAsync(new TimeSpan(12, 5, 0));
        var call = await NextCallAsync();

        // Assert
        steps.ShouldBe(HourSteps(12, TimeSpan.FromMinutes(5)));
        call.Date.ShouldBe(Day.AddDays(1));
    }

    [Fact]
    public async Task ExecuteAsync_OtherException_EndsTheServiceWithIt()
    {
        // Arrange
        await StartAsync(Noon);
        var exception = new InvalidOperationException("The retention policy returned null.");

        // Act
        (await NextCallAsync()).Throw(exception);
        var thrown = await Should.ThrowAsync<InvalidOperationException>(Service.ExecuteTask!);

        // Assert
        thrown.ShouldBeSameAs(exception);
    }

    [Fact]
    public async Task ExecuteAsync_CancellationNotFromTheHost_EndsTheServiceCancelled()
    {
        // Arrange
        await StartAsync(Noon);

        // Act
        (await NextCallAsync()).Throw(new OperationCanceledException("Another token was cancelled."));
        await Should.ThrowAsync<OperationCanceledException>(Service.ExecuteTask!);

        // Assert
        Service.ExecuteTask!.IsCanceled.ShouldBeTrue();
    }

    [Fact]
    public async Task ExecuteAsync_StoppedWhileWaiting_EndsQuietly()
    {
        // Arrange: 00:00 in Warsaw, waiting for 00:05.
        await StartAsync(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero));
        await NextTimerAsync();

        // Act
        await Service.StopAsync(Token);

        // Assert
        Service.ExecuteTask!.Status.ShouldBe(TaskStatus.RanToCompletion);
        Refresher.Calls.Count.ShouldBe(0);
        Logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_StoppedWhileRefreshing_CancelsTheAttemptAndEndsQuietly()
    {
        // Arrange
        await StartAsync(Noon);
        var call = await NextCallAsync();

        // Act
        await Service.StopAsync(Token);

        // Assert
        call.CancellationToken.IsCancellationRequested.ShouldBeTrue();
        Service.ExecuteTask!.Status.ShouldBe(TaskStatus.RanToCompletion);
        Logger.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_Key_RefreshesTheKeysRefresher()
    {
        // Arrange
        await StartAsync(Noon, serviceKey: "tenant");

        // Act
        var call = await NextCallAsync();

        // Assert
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_DefaultSetupOnAContainerWithoutKeyedServices_RefreshesTheUnkeyedRefresher()
    {
        // Arrange: a container that can't resolve by key fails any keyed lookup, even one for a null key.
        await StartAsync(Noon, scopeFactory: new UnkeyedScopeFactory(Refresher));

        // Act
        var call = await NextCallAsync();

        // Assert
        call.Date.ShouldBe(Day);
    }

    [Fact]
    public async Task ExecuteAsync_EachAttempt_ResolvesTheRefresherInAScopeItDisposes()
    {
        // Arrange
        var disposals = 0;
        await StartAsync(Noon, configureServices: services => services.AddScoped<IWhiteListFlatFileRefresher>(
            _ => new DisposableRefresher(Refresher, () => Interlocked.Increment(ref disposals))));

        // Act
        var first = await NextCallAsync();
        var disposalsDuringTheAttempt = Volatile.Read(ref disposals);
        first.Fail(new TestError("not yet"));
        var wait = await NextTimerAsync();
        var disposalsAfterTheAttempt = Volatile.Read(ref disposals);
        Clock.Advance(wait);
        (await NextCallAsync()).Succeed();
        await NextTimerAsync();

        // Assert
        disposalsDuringTheAttempt.ShouldBe(0);
        disposalsAfterTheAttempt.ShouldBe(1);
        Volatile.Read(ref disposals).ShouldBe(2);
    }

    private static WhiteListFlatFileRateLimitExceededError RateLimited(TimeSpan? retryAfter)
        => new("Too many requests.", retryAfter, HttpStatusCode.TooManyRequests, retryAfterEstimated: false);
}
