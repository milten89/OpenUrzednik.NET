using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// Shared helpers over the service's harness (ServiceHarness); tests are in one file per method or concern. The hot store is a test double
// that reports a damage when the test says so; the last step of a repair is observed by its log entry, which the service writes once the
// day has left its queue, or by the next step it causes.
public sealed partial class WhiteListFlatFileRepairServiceTest : IAsyncDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET, UTC+1).
    private static readonly DateTimeOffset Noon = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 20);
    private static readonly DateTime OtherDay = new(2019, 11, 18);

    private readonly DamageReportingStore _store = new();

    private readonly ServiceHarness<WhiteListFlatFileRepairService> _harness = new(Noon,
        static (refresher, options, timeProvider, logger) => new WhiteListFlatFileRepairService(refresher, options, timeProvider, logger));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ScriptedRefresher Refresher => _harness.Refresher;

    private RecordingLogger Logger => _harness.Logger;

    private TimerRecordingTimeProvider Clock => _harness.Clock;

    private WhiteListFlatFileRepairService Service => _harness.Service;

    public ValueTask DisposeAsync() => _harness.DisposeAsync();

    // Starts the service at noon, with the damage-reporting store as the setup's hot store unless the test registers another one.
    private Task StartAsync(Action<WhiteListFlatFileDailyRefreshOptions>? configure = null, string? serviceKey = null,
        Action<IServiceCollection>? configureServices = null, IServiceScopeFactory? scopeFactory = null, DateTimeOffset? now = null,
        bool startExecute = true)
        => _harness.StartAsync(now ?? Noon, configure, serviceKey, services =>
        {
            services.AddKeyedSingleton<IWhiteListFlatFileStore>(serviceKey, _store);
            configureServices?.Invoke(services);
        }, scopeFactory: scopeFactory, startExecute: startExecute);

    private Task<RefreshCall> NextRepairAsync() => _harness.TakeAsync(Refresher.Repairs);

    private Task<LoggedEntry> NextEntryAsync() => _harness.TakeAsync(Logger.Written);

    // The next timer that ends: an idle service waits without an end, for which the netstandard2.0 build creates a timer that never fires.
    private async Task<TimeSpan> NextTimerAsync()
    {
        var wait = await _harness.NextTimerAsync();
        while (wait == Timeout.InfiniteTimeSpan)
            wait = await _harness.NextTimerAsync();

        return wait;
    }

    // Answers the next repair with a failure and returns the wait the service then starts.
    private async Task<TimeSpan> FailNextAsync(OpenUrzednikError error)
    {
        (await NextRepairAsync()).Fail(error);
        return await NextTimerAsync();
    }
}
