using System.Reflection;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

// Shared helpers; tests are in one file per method or concern. Each test starts the service on a fake clock with a scripted refresher,
// then follows it step by step: it takes the next timer the service creates (its due time) or the next refresher call, answers it, and
// advances the clock. No step polls or waits on real time; a take fails at once when the service ends instead. The service waits at most
// an hour at a time, so a longer wait is a series of timers (WaitOutAsync).
public sealed partial class WhiteListFlatFileDailyRefreshServiceTest : IAsyncDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET, UTC+1).
    private static readonly DateTimeOffset Noon = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly ScriptedRefresher _refresher = new();
    private readonly RecordingLogger _logger = new();
    private ServiceProvider? _provider;
    private WhiteListFlatFileDailyRefreshService? _service;
    private readonly CancellationTokenSource _stop = new();
    private Task? _executeTask;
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

        _stop.Dispose();
    }

    // Starts the service of the default setup (or of a key's) at the given time, with the scripted refresher as the setup's refresher.
    private async Task StartAsync(DateTimeOffset now, Action<WhiteListFlatFileDailyRefreshOptions>? configure = null, string? serviceKey = null,
        Action<IServiceCollection>? configureServices = null, Func<TimeSpan, TimeSpan>? shortenTimers = null,
        IServiceScopeFactory? scopeFactory = null, bool startExecute = true)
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
        _service = new WhiteListFlatFileDailyRefreshService(scopeFactory ?? _provider.GetRequiredService<IServiceScopeFactory>(), serviceKey, options, _clock,
            _logger);
        if (startExecute)
            await _service.StartAsync(Token);
    }

    // Starts the service the way a host before .NET 10 does: ExecuteAsync runs on the caller's thread up to its first await that isn't
    // complete, and that thread has a SynchronizationContext that counts posts, as a UI or classic ASP.NET one would. BackgroundService
    // .StartAsync of .NET 10 runs ExecuteAsync on a thread-pool thread, where no context reaches it, so this calls ExecuteAsync itself.
    // Stop it with StopOnContextAsync.
    private async Task<CountingSynchronizationContext> StartOnContextAsync(DateTimeOffset now, Action<IServiceCollection>? configureServices = null)
    {
        await StartAsync(now, configureServices: configureServices, startExecute: false);
        var execute = typeof(BackgroundService).GetMethod("ExecuteAsync", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("BackgroundService has no ExecuteAsync.");
        var context = new CountingSynchronizationContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            _executeTask = (Task)execute.Invoke(Service, [_stop.Token])!;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        return context;
    }

    // Stops the service started by StartOnContextAsync and waits for it to end.
    private async Task StopOnContextAsync()
    {
        await _stop.CancelAsync();
        await (_executeTask ?? throw new InvalidOperationException("The service hasn't started."));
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

    // Follows a wait of the given length: takes each timer the service creates and advances the clock by its due time, until the clock is
    // the given time later (short by shortBy on the last timer). Returns the timers' due times.
    private async Task<List<TimeSpan>> WaitOutAsync(TimeSpan wait, TimeSpan shortBy = default)
    {
        var steps = new List<TimeSpan>();
        var waited = TimeSpan.Zero;
        while (waited < wait)
        {
            var step = await NextTimerAsync();
            steps.Add(step);
            waited += step;
            _clock.Advance(waited < wait ? step : step - shortBy);
        }

        return steps;
    }

    // The timers of a wait of whole hours and the rest: one hour each, then the rest.
    private static List<TimeSpan> HourSteps(int hours, TimeSpan rest = default)
    {
        var steps = Enumerable.Repeat(TimeSpan.FromHours(1), hours).ToList();
        if (rest > TimeSpan.Zero)
            steps.Add(rest);

        return steps;
    }

    private async Task<T> TakeAsync<T>(SignalQueue<T> queue)
    {
        var take = queue.TakeAsync();
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = Token.Register(() => cancelled.TrySetCanceled(Token));
        var executeTask = _executeTask ?? Service.ExecuteTask ?? throw new InvalidOperationException("The service hasn't started.");
        var first = await Task.WhenAny(take, executeTask, cancelled.Task);
        if (first == take)
            return await take;

        await first;
        throw new InvalidOperationException("The service ended while the test waited for its next step.");
    }
}
