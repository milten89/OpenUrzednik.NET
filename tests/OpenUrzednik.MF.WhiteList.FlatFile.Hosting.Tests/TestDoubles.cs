using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

/// <summary>
/// Items one side produces and the test takes in order, without polling: a take waits for the next item, and a take of an item already
/// there completes at once. The waits complete asynchronously, so the producer never runs the test's code.
/// </summary>
internal sealed class SignalQueue<T>
{
    private readonly object _gate = new();
    private readonly Queue<T> _items = new();
    private readonly Queue<TaskCompletionSource<T>> _waiters = new();

    public int Count
    {
        get
        {
            lock (_gate)
                return _items.Count;
        }
    }

    public void Add(T item)
    {
        TaskCompletionSource<T>? waiter = null;
        lock (_gate)
        {
            if (_waiters.Count > 0)
                waiter = _waiters.Dequeue();
            else
                _items.Enqueue(item);
        }

        waiter?.SetResult(item);
    }

    public Task<T> TakeAsync()
    {
        lock (_gate)
        {
            if (_items.Count > 0)
                return Task.FromResult(_items.Dequeue());

            var waiter = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
            return waiter.Task;
        }
    }
}

/// <summary>
/// A fake clock that also reports each timer's due time as it is created, so a test can wait for the service to start waiting, check
/// how long it waits, and advance the clock by exactly that much. <see cref="ShortenTimers"/> makes the timers fire early.
/// </summary>
internal sealed class TimerRecordingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
{
    /// <summary>The due time of each timer created, as requested.</summary>
    public SignalQueue<TimeSpan> Timers { get; } = new();

    /// <summary>When set, the due time each timer gets instead of the requested one.</summary>
    public Func<TimeSpan, TimeSpan>? ShortenTimers { get; set; }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, ShortenTimers is null ? dueTime : ShortenTimers(dueTime), period);
        Timers.Add(dueTime);
        return timer;
    }
}

/// <summary>One call of <see cref="ScriptedRefresher"/>: the day asked for, and the result the test gives it.</summary>
internal sealed class RefreshCall(DateTime date, CancellationToken cancellationToken)
{
    private readonly TaskCompletionSource<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> _result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DateTime Date { get; } = date;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Result => _result.Task;

    public void Succeed(WhiteListFlatFileRefreshSource source = WhiteListFlatFileRefreshSource.Download, int deletedDays = 0)
        => _result.SetResult(OpenUrzednikResult.Success(TestResults.Refreshed(Date, source, deletedDays)));

    public void Fail(OpenUrzednikError error) => _result.SetResult(OpenUrzednikResult.Failure<WhiteListFlatFileRefreshResult>(error));

    public void Throw(Exception exception) => _result.SetException(exception);

    public void Cancel() => _result.TrySetCanceled(CancellationToken);
}

/// <summary>
/// A refresher whose every <see cref="RefreshAsync(DateTime, CancellationToken)"/> call waits for the test's answer; a cancelled token
/// cancels the call, as the real refresher's does.
/// </summary>
internal sealed class ScriptedRefresher : IWhiteListFlatFileRefresher
{
    public SignalQueue<RefreshCall> Calls { get; } = new();

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh asks for its own date.");

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default)
    {
        var call = new RefreshCall(date, cancellationToken);
        cancellationToken.Register(call.Cancel);
        Calls.Add(call);
        return call.Result;
    }

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh never restores.");
}

/// <summary>A refresher resolved per scope, which forwards to the scripted one and counts its disposals.</summary>
internal sealed class DisposableRefresher(ScriptedRefresher inner, Action disposed) : IWhiteListFlatFileRefresher, IDisposable
{
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default)
        => inner.RefreshAsync(cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default)
        => inner.RefreshAsync(date, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default)
        => inner.RestoreAsync(date, cancellationToken);

    public void Dispose() => disposed();
}

/// <summary>
/// A refresher resolved per scope that answers at once, so the attempt reaches the scope's disposal on the thread that started it, and
/// whose disposal is asynchronous and stays open until the test completes <paramref name="disposal"/>.
/// </summary>
internal sealed class AsyncDisposedRefresher(Task disposal) : IWhiteListFlatFileRefresher, IAsyncDisposable
{
    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh asks for its own date.");

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default)
        => Task.FromResult(OpenUrzednikResult.Success(TestResults.Refreshed(date, WhiteListFlatFileRefreshSource.Download, deletedDays: 0)));

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh never restores.");

    public ValueTask DisposeAsync() => new(disposal);
}

/// <summary>
/// A scope factory over a service provider that implements only <see cref="IServiceProvider"/>, as a container without keyed services
/// does: it hands out <paramref name="refresher"/> for the unkeyed <see cref="IWhiteListFlatFileRefresher"/> and nothing else.
/// </summary>
internal sealed class UnkeyedScopeFactory(IWhiteListFlatFileRefresher refresher) : IServiceScopeFactory
{
    public IServiceScope CreateScope() => new Scope(refresher);

    private sealed class Scope(IWhiteListFlatFileRefresher refresher) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType) => serviceType == typeof(IWhiteListFlatFileRefresher) ? refresher : null;

        public void Dispose()
        {
        }
    }
}

/// <summary>One entry of <see cref="RecordingLogger"/>, with its values by name.</summary>
internal sealed record LoggedEntry(OpenUrzednikLogLevel Level, OpenUrzednikEventId EventId, Exception? Exception, string Template,
    IReadOnlyDictionary<string, object?> Values);

/// <summary>A logger that keeps every entry with its named values, every level enabled.</summary>
internal sealed class RecordingLogger : IOpenUrzednikLogger
{
    private readonly object _gate = new();
    private readonly List<LoggedEntry> _entries = [];

    public IReadOnlyList<LoggedEntry> Entries
    {
        get
        {
            lock (_gate)
                return [.. _entries];
        }
    }

    public bool IsEnabled(OpenUrzednikLogLevel level) => true;

    public void Log(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string messageTemplate)
        => Add(level, eventId, exception, messageTemplate, []);

    public void Log<T0>(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string messageTemplate, string name0, T0 value0)
        => Add(level, eventId, exception, messageTemplate, [new(name0, value0)]);

    public void Log<T0, T1>(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string messageTemplate,
        string name0, T0 value0, string name1, T1 value1)
        => Add(level, eventId, exception, messageTemplate, [new(name0, value0), new(name1, value1)]);

    public void Log<T0, T1, T2>(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string messageTemplate,
        string name0, T0 value0, string name1, T1 value1, string name2, T2 value2)
        => Add(level, eventId, exception, messageTemplate, [new(name0, value0), new(name1, value1), new(name2, value2)]);

    public void Log(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string messageTemplate,
        IReadOnlyList<KeyValuePair<string, object?>> properties)
        => Add(level, eventId, exception, messageTemplate, properties);

    private void Add(OpenUrzednikLogLevel level, OpenUrzednikEventId eventId, Exception? exception, string template,
        IReadOnlyList<KeyValuePair<string, object?>> values)
    {
        var byName = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var value in values)
            byName.Add(value.Key, value.Value);

        lock (_gate)
            _entries.Add(new LoggedEntry(level, eventId, exception, template, byName));
    }
}

/// <summary>Refresh results for the scripted refresher.</summary>
internal static class TestResults
{
    public static WhiteListFlatFileRefreshResult Refreshed(DateTime date, WhiteListFlatFileRefreshSource source, int deletedDays)
        => new(new WhiteListFlatFileDayInfo(date, 5000, ["XXXXXXXXXXXXXXYYYYYYYYXXXXXX"], 1234, 56), source,
            [.. Enumerable.Range(1, deletedDays).Select(days => date.AddDays(-days))], replacedDamagedArchive: false, damagedBlockCount: 0);
}
