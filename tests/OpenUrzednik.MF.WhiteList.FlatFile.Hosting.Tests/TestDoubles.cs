using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

/// <summary>One refresh or repair asked of <see cref="ScriptedRefresher"/>: the day asked for, and the result the test gives it.</summary>
internal sealed class RefreshCall(DateTime date, CancellationToken cancellationToken)
{
    private readonly TaskCompletionSource<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> _result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public DateTime Date { get; } = date;

    public CancellationToken CancellationToken { get; } = cancellationToken;

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Result => _result.Task;

    public void Succeed(WhiteListFlatFileRefreshSource source = WhiteListFlatFileRefreshSource.Download, int deletedDays = 0)
        => _result.SetResult(OpenUrzednikResult.Success(TestResults.Refreshed(Date, source, deletedDays)));

    public void Fail(params OpenUrzednikError[] errors) => _result.SetResult(OpenUrzednikResult.Failure<WhiteListFlatFileRefreshResult>(errors));

    public void Throw(Exception exception) => _result.SetException(exception);

    public void Cancel() => _result.TrySetCanceled(CancellationToken);
}

/// <summary>
/// A refresher whose every <see cref="RefreshAsync(DateTime, CancellationToken)"/> and <see cref="RepairAsync"/> call waits for the test's
/// answer; a cancelled token cancels the call, as the real refresher's does.
/// </summary>
internal sealed class ScriptedRefresher : IWhiteListFlatFileRefresher
{
    public Signals<RefreshCall> Calls { get; } = new();

    public Signals<RefreshCall> Repairs { get; } = new();

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh asks for its own date.");

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateTime date, CancellationToken cancellationToken = default)
        => Ask(Calls, date, cancellationToken);

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(DateTime date, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The hosted services never restore.");

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(DateTime date, CancellationToken cancellationToken = default)
        => Ask(Repairs, date, cancellationToken);

    private static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Ask(Signals<RefreshCall> calls, DateTime date,
        CancellationToken cancellationToken)
    {
        var call = new RefreshCall(date, cancellationToken);
        cancellationToken.Register(call.Cancel);
        calls.Add(call);
        return call.Result;
    }
}

/// <summary>The calls that the hosted services make through <see cref="WhiteListFlatFileSetupRefresher.RunAsync"/>.</summary>
internal static class SetupCalls
{
    public static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Refresh(IWhiteListFlatFileRefresher refresher, DateTime date,
        CancellationToken cancellationToken)
        => refresher.RefreshAsync(date, cancellationToken);

    public static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> Repair(IWhiteListFlatFileRefresher refresher, DateTime date,
        CancellationToken cancellationToken)
        => refresher.RepairAsync(date, cancellationToken);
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

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(DateTime date, CancellationToken cancellationToken = default)
        => inner.RepairAsync(date, cancellationToken);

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
        => throw new NotSupportedException("The hosted services never restore.");

    public Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(DateTime date, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The daily refresh never repairs.");

    public ValueTask DisposeAsync() => new(disposal);
}

/// <summary>
/// A scope factory over a service provider that implements only <see cref="IServiceProvider"/>, as a container without keyed services
/// does: it hands out <paramref name="refresher"/> and <paramref name="store"/> for their unkeyed interfaces and nothing else.
/// </summary>
internal sealed class UnkeyedScopeFactory(IWhiteListFlatFileRefresher refresher, IWhiteListFlatFileStore? store = null) : IServiceScopeFactory
{
    public IServiceScope CreateScope() => new Scope(refresher, store);

    private sealed class Scope(IWhiteListFlatFileRefresher refresher, IWhiteListFlatFileStore? store) : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;

        public object? GetService(Type serviceType)
            => serviceType == typeof(IWhiteListFlatFileRefresher) ? refresher : serviceType == typeof(IWhiteListFlatFileStore) ? store : null;

        public void Dispose()
        {
        }
    }
}

/// <summary>A hot store that reports the damage the test tells it to; the services never call it otherwise.</summary>
internal sealed class DamageReportingStore : IWhiteListFlatFileStore, IWhiteListFlatFileDamageSource
{
    private EventHandler<WhiteListFlatFileDayDamagedEventArgs>? _dayDamaged;

    public event EventHandler<WhiteListFlatFileDayDamagedEventArgs>? DayDamaged
    {
        add
        {
            _dayDamaged += value;
            Subscriptions++;
        }

        remove
        {
            _dayDamaged -= value;
            Subscriptions--;
        }
    }

    public int Subscriptions { get; private set; }

    public void Report(DateTime day)
        => _dayDamaged?.Invoke(this, new WhiteListFlatFileDayDamagedEventArgs(day, new WhiteListFlatFileBlockDamagedError("A block is damaged.", 4096)));

    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}

/// <summary>One entry of <see cref="RecordingLogger"/>, with its values by name.</summary>
internal sealed record LoggedEntry(OpenUrzednikLogLevel Level, OpenUrzednikEventId EventId, Exception? Exception, string Template,
    IReadOnlyDictionary<string, object?> Values);

/// <summary>
/// A logger that keeps every entry with its named values, every level enabled, and hands each to the test as it is written
/// (<see cref="Written"/>).
/// </summary>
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

    public Signals<LoggedEntry> Written { get; } = new();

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

        var entry = new LoggedEntry(level, eventId, exception, template, byName);
        lock (_gate)
            _entries.Add(entry);

        Written.Add(entry);
    }
}

/// <summary>Refresh results for the scripted refresher.</summary>
internal static class TestResults
{
    public static WhiteListFlatFileRefreshResult Refreshed(DateTime date, WhiteListFlatFileRefreshSource source, int deletedDays)
        => new(new WhiteListFlatFileDayInfo(date, 5000, ["XXXXXXXXXXXXXXYYYYYYYYXXXXXX"], 1234, 56), source,
            [.. Enumerable.Range(1, deletedDays).Select(days => date.AddDays(-days))], replacedDamagedArchive: false, damagedBlockCount: 0);
}
