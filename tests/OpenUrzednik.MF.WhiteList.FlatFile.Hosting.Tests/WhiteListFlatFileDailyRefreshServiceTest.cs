using Microsoft.Extensions.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// Shared helpers; tests are in one file per method or concern. Each test starts the service on a fake clock with a scripted refresher,
// then follows it step by step: it takes the next timer the service creates (its due time) or the next refresher call, answers it, and
// advances the clock. No step polls or waits on real time; a take fails at once when the service ends instead.
public sealed partial class WhiteListFlatFileDailyRefreshServiceTest : IAsyncDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET, UTC+1).
    private static readonly DateTimeOffset Noon = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly ScriptedRefresher _refresher = new();
    private readonly RecordingLogger _logger = new();
    private ServiceProvider? _provider;
    private WhiteListFlatFileDailyRefreshService? _service;
    private TimerRecordingTimeProvider _clock = new(Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private WhiteListFlatFileDailyRefreshService Service => _service ?? throw new InvalidOperationException("Start the service first.");

    public async ValueTask DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        if (_provider is not null)
            await _provider.DisposeAsync();
    }

    // Starts the service of the default setup (or of a key's) at the given time, with the scripted refresher as the setup's refresher.
    private async Task StartAsync(DateTimeOffset now, Action<WhiteListFlatFileDailyRefreshOptions>? configure = null, string? serviceKey = null,
        Action<IServiceCollection>? configureServices = null, Func<TimeSpan, TimeSpan>? shortenTimers = null)
    {
        // Set before the start: the service may create its first timer before StartAsync returns.
        _clock = new TimerRecordingTimeProvider(now) { ShortenTimers = shortenTimers };
        var services = new ServiceCollection();
        if (configureServices is not null)
            configureServices(services);
        else if (serviceKey is null)
            services.AddSingleton<IWhiteListFlatFileRefresher>(_refresher);
        else
            services.AddKeyedSingleton<IWhiteListFlatFileRefresher>(serviceKey, _refresher);

        // A test starts the service once; nothing to dispose before.
        if (_provider is not null)
            await _provider.DisposeAsync();

        _provider = services.BuildServiceProvider();
        var options = new WhiteListFlatFileDailyRefreshOptions();
        configure?.Invoke(options);
        _service?.Dispose();
        _service = new WhiteListFlatFileDailyRefreshService(_provider.GetRequiredService<IServiceScopeFactory>(), serviceKey, options, _clock, _logger);
        await _service.StartAsync(Token);
    }

    // The next refresher call, or the service's own exception when it ends first.
    private Task<RefreshCall> NextCallAsync() => TakeAsync(_refresher.Calls);

    // The due time of the next timer the service creates, or the service's own exception when it ends first.
    private Task<TimeSpan> NextTimerAsync() => TakeAsync(_clock.Timers);

    // Answers the next call with a failure and returns the wait the service then starts.
    private async Task<TimeSpan> FailNextAsync(Core.Errors.OpenUrzednikError error)
    {
        (await NextCallAsync()).Fail(error);
        return await NextTimerAsync();
    }

    private async Task<T> TakeAsync<T>(SignalQueue<T> queue)
    {
        var take = queue.TakeAsync();
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = Token.Register(() => cancelled.TrySetCanceled(Token));
        var executeTask = Service.ExecuteTask ?? throw new InvalidOperationException("The service hasn't started.");
        var first = await Task.WhenAny(take, executeTask, cancelled.Task);
        if (first == take)
            return await take;

        await first;
        throw new InvalidOperationException("The service ended while the test waited for its next step.");
    }
}
