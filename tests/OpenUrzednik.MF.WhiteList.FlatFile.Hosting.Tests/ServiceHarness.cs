using System.Reflection;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

/// <summary>
/// One hosted service of a setup under test, on a fake clock with a scripted refresher and a recording logger. A test starts it, then
/// follows it step by step: it takes the next timer the service creates (its due time), refresher call or log entry, answers it, and
/// advances the clock. No step polls or waits on real time; a take fails at once when the service ends instead.
/// </summary>
/// <param name="start">The fake clock's time before the service starts.</param>
/// <param name="create">Creates the service.</param>
internal sealed class ServiceHarness<TService>(DateTimeOffset start,
    Func<WhiteListFlatFileSetupRefresher, WhiteListFlatFileDailyRefreshOptions, TimeProvider, IOpenUrzednikLogger, TService> create) : IAsyncDisposable
    where TService : BackgroundService
{
    private readonly CancellationTokenSource _stop = new();
    private ServiceProvider? _provider;
    private WhiteListFlatFileSetupRefresher? _setup;
    private TService? _service;
    private Task? _executeTask;

    public ScriptedRefresher Refresher { get; } = new();

    public RecordingLogger Logger { get; } = new();

    public TimerRecordingTimeProvider Clock { get; private set; } = new(start);

    public TService Service => _service ?? throw new InvalidOperationException("Start the service first.");

    /// <summary>The setup's refresher, which the service shares with the setup's other service.</summary>
    public WhiteListFlatFileSetupRefresher Setup => _setup ?? throw new InvalidOperationException("Start the service first.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        _setup?.Dispose();
        if (_provider is not null)
            await _provider.DisposeAsync();

        _stop.Dispose();
    }

    /// <summary>
    /// Starts the service of the default setup (or of a key's) at the given time, with the scripted refresher as the setup's refresher
    /// unless <paramref name="configureServices"/> registers another one.
    /// </summary>
    public async Task StartAsync(DateTimeOffset now, Action<WhiteListFlatFileDailyRefreshOptions>? configure = null, string? serviceKey = null,
        Action<IServiceCollection>? configureServices = null, Func<TimeSpan, TimeSpan>? shortenTimers = null,
        IServiceScopeFactory? scopeFactory = null, bool startExecute = true)
    {
        // Set before the start: the service may create its first timer before StartAsync returns.
        Clock = new TimerRecordingTimeProvider(now) { ShortenTimers = shortenTimers };
        var services = new ServiceCollection();
        // A key that is null registers the refresher without one; a registration of the test's own comes later and wins.
        services.AddKeyedSingleton<IWhiteListFlatFileRefresher>(serviceKey, Refresher);
        configureServices?.Invoke(services);

        // A test starts the service once; nothing to dispose before.
        if (_provider is not null)
            await _provider.DisposeAsync();

        _provider = services.BuildServiceProvider();
        var options = new WhiteListFlatFileDailyRefreshOptions();
        configure?.Invoke(options);
        _setup?.Dispose();
        _setup = new WhiteListFlatFileSetupRefresher(scopeFactory ?? _provider.GetRequiredService<IServiceScopeFactory>(), serviceKey);
        _service?.Dispose();
        _service = create(_setup, options, Clock, Logger);
        if (startExecute)
            await _service.StartAsync(Token);
    }

    /// <summary>
    /// Starts the service the way a host before .NET 10 does: ExecuteAsync runs on the caller's thread up to its first await that isn't
    /// complete, and that thread has a SynchronizationContext that counts posts, as a UI or classic ASP.NET one would. BackgroundService
    /// .StartAsync of .NET 10 runs ExecuteAsync on a thread-pool thread, where no context reaches it, so this calls ExecuteAsync itself.
    /// Stop it with <see cref="StopOnContextAsync"/>.
    /// </summary>
    public async Task<CountingSynchronizationContext> StartOnContextAsync(DateTimeOffset now, Action<IServiceCollection>? configureServices = null)
    {
        await StartAsync(now, configureServices: configureServices, startExecute: false);
        return ExecuteOnContext();
    }

    /// <summary>The execution part of <see cref="StartOnContextAsync"/>, for a service that the test prepared itself.</summary>
    public CountingSynchronizationContext ExecuteOnContext()
    {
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

    /// <summary>Stops the service started by <see cref="StartOnContextAsync"/> and waits for it to end.</summary>
    public async Task StopOnContextAsync()
    {
        await _stop.CancelAsync();
        await (_executeTask ?? throw new InvalidOperationException("The service hasn't started."));
    }

    /// <summary>The due time of the next timer the service creates, or the service's own exception when it ends first.</summary>
    public Task<TimeSpan> NextTimerAsync() => TakeAsync(Clock.Timers);

    /// <summary>
    /// Follows a wait of the given length: takes each timer the service creates and advances the clock by its due time, until the clock is
    /// the given time later (short by <paramref name="shortBy"/> on the last timer). Returns the timers' due times.
    /// </summary>
    public async Task<List<TimeSpan>> WaitOutAsync(TimeSpan wait, TimeSpan shortBy = default)
    {
        var steps = new List<TimeSpan>();
        var waited = TimeSpan.Zero;
        while (waited < wait)
        {
            var step = await NextTimerAsync();
            steps.Add(step);
            waited += step;
            Clock.Advance(waited < wait ? step : step - shortBy);
        }

        return steps;
    }

    /// <summary>The next item the service produces, or the service's own exception when it ends first.</summary>
    public Task<T> TakeAsync<T>(Signals<T> queue)
        => ServiceSteps.TakeAsync(queue, _executeTask ?? Service.ExecuteTask ?? throw new InvalidOperationException("The service hasn't started."));
}

/// <summary>Takes what a running service produces.</summary>
internal static class ServiceSteps
{
    // The real clock, as a hang guard that fails a test instead of letting it hang (testing.md): a step of a service on a fake clock
    // arrives at once, so only a broken service reaches the limit. A mutant that leaves out a step would hold the test until Stryker's
    // time limit, and its covering tests run one after another, so each would wait; under Stryker the limit is short, and once a step
    // hung in a test run (Stryker gives each mutant its own run, xUnit a new TestAssembly for it), the steps that follow fail at once.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("STRYKER_MUTANT_FILE") is null ? 30 : 3);

    private static readonly ConditionalWeakTable<object, object> HungRuns = new();

    /// <summary>
    /// The next item of the queue, or the exception of <paramref name="executeTask"/> when the service ends first, or a
    /// <see cref="TimeoutException"/> when neither comes within the limit (at once, when a step of this test run already hung).
    /// </summary>
    public static async Task<T> TakeAsync<T>(Signals<T> queue, Task executeTask)
    {
        var token = TestContext.Current.CancellationToken;
        var run = (object?)TestContext.Current.TestAssembly ?? HungRuns;
        var hung = HungRuns.TryGetValue(run, out _);
        var take = queue.TakeAsync();
        var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => cancelled.TrySetCanceled(token));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var expired = Task.Delay(hung ? TimeSpan.Zero : Limit, TimeProvider.System, stop.Token);
        try
        {
            var first = await Task.WhenAny(take, executeTask, cancelled.Task, expired);
            if (first == take)
                return await take;

            if (first == expired)
            {
                _ = HungRuns.GetValue(run, static key => key);
                throw new TimeoutException(hung
                    ? "A step of this test run hung already: the test fails at once."
                    : "The service gave no next step within " + Limit + ".");
            }

            await first;
            throw new InvalidOperationException("The service ended while the test waited for its next step.");
        }
        finally
        {
            await stop.CancelAsync();
        }
    }
}
