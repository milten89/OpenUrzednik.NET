using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// Shared helpers over the service's harness (ServiceHarness); tests are in one file per method or concern. The service waits at most an
// hour at a time, so a longer wait is a series of timers (WaitOutAsync).
public sealed partial class WhiteListFlatFileDailyRefreshServiceTest : IAsyncDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET, UTC+1).
    private static readonly DateTimeOffset Noon = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly ServiceHarness<WhiteListFlatFileDailyRefreshService> _harness = new(Noon,
        static (refresher, options, timeProvider, logger) => new WhiteListFlatFileDailyRefreshService(refresher, options, timeProvider, logger));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ScriptedRefresher Refresher => _harness.Refresher;

    private RecordingLogger Logger => _harness.Logger;

    private TimerRecordingTimeProvider Clock => _harness.Clock;

    private WhiteListFlatFileDailyRefreshService Service => _harness.Service;

    public ValueTask DisposeAsync() => _harness.DisposeAsync();

    private Task StartAsync(DateTimeOffset now, Action<WhiteListFlatFileDailyRefreshOptions>? configure = null, string? serviceKey = null,
        Action<IServiceCollection>? configureServices = null, Func<TimeSpan, TimeSpan>? shortenTimers = null,
        IServiceScopeFactory? scopeFactory = null)
        => _harness.StartAsync(now, configure, serviceKey, configureServices, shortenTimers, scopeFactory);

    private Task<CountingSynchronizationContext> StartOnContextAsync(DateTimeOffset now, Action<IServiceCollection>? configureServices = null)
        => _harness.StartOnContextAsync(now, configureServices);

    private Task StopOnContextAsync() => _harness.StopOnContextAsync();

    private Task<RefreshCall> NextCallAsync() => _harness.TakeAsync(Refresher.Calls);

    private Task<TimeSpan> NextTimerAsync() => _harness.NextTimerAsync();

    private Task<List<TimeSpan>> WaitOutAsync(TimeSpan wait, TimeSpan shortBy = default) => _harness.WaitOutAsync(wait, shortBy);

    // Answers the next call with a failure and returns the wait the service then starts.
    private async Task<TimeSpan> FailNextAsync(Core.Errors.OpenUrzednikError error)
    {
        (await NextCallAsync()).Fail(error);
        return await NextTimerAsync();
    }

    // The timers of a wait of whole hours and the rest: one hour each, then the rest.
    private static List<TimeSpan> HourSteps(int hours, TimeSpan rest = default)
    {
        var steps = Enumerable.Repeat(TimeSpan.FromHours(1), hours).ToList();
        if (rest > TimeSpan.Zero)
            steps.Add(rest);

        return steps;
    }
}
