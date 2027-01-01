using Microsoft.Extensions.Hosting;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Transport.Http;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// Repairs the days that the hot store of one setup (the default one or a key's) reports as damaged (#554): it subscribes to the store when
/// that is an <see cref="IWhiteListFlatFileDamageSource"/>, and replaces each reported day through
/// <see cref="IWhiteListFlatFileRefresher.RepairAsync"/>, one day at a time and never during the setup's daily refresh. A failed repair is
/// tried again with the daily refresh's delays, up to its number of attempts; then the service logs an error and forgets the day until the
/// store reports it again.
/// </summary>
/// <remarks>
/// A report only queues the day, so it costs the lookup that found the damage almost nothing. A day reported again while it is queued or
/// repaired isn't queued twice: its next repair replaces the whole day. The queue is the process's own: after a restart, the store reports
/// the damage again when a lookup finds it. Exceptions are handled as the daily refresh handles them.
/// </remarks>
internal sealed class WhiteListFlatFileRepairService : BackgroundService
{
    private static readonly OpenUrzednikEventId RepairSucceeded =
        new(WhiteListFlatFileLogEvents.RepairSucceeded, nameof(WhiteListFlatFileLogEvents.RepairSucceeded));

    private static readonly OpenUrzednikEventId RepairAttemptFailed =
        new(WhiteListFlatFileLogEvents.RepairAttemptFailed, nameof(WhiteListFlatFileLogEvents.RepairAttemptFailed));

    private static readonly OpenUrzednikEventId RepairFileSystemFailed =
        new(WhiteListFlatFileLogEvents.RepairFileSystemFailed, nameof(WhiteListFlatFileLogEvents.RepairFileSystemFailed));

    private static readonly OpenUrzednikEventId RepairGaveUp =
        new(WhiteListFlatFileLogEvents.RepairGaveUp, nameof(WhiteListFlatFileLogEvents.RepairGaveUp));

    private static readonly OpenUrzednikEventId RepairDayMissing =
        new(WhiteListFlatFileLogEvents.RepairDayMissing, nameof(WhiteListFlatFileLogEvents.RepairDayMissing));

    private readonly WhiteListFlatFileSetupRefresher _refresher;
    private readonly WhiteListFlatFileDailyRefreshOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IOpenUrzednikLogger _logger;

    // The reported days, in the order of their reports, and the signal of a new one; only under the list's lock. A day leaves the list when
    // it is repaired, gone or given up.
    private readonly List<PendingDay> _pending = [];
    private TaskCompletionSource<bool> _reported = NewSignal();
    private IWhiteListFlatFileDamageSource? _source;

    /// <summary>Creates the service of one setup.</summary>
    /// <param name="refresher">The setup's refresher and hot store, shared with its daily refresh.</param>
    /// <param name="options">The setup's validated daily refresh options; the repair uses their delays and number of attempts.</param>
    /// <param name="timeProvider">The clock and the timers of the retries.</param>
    /// <param name="logger">The service's logger.</param>
    internal WhiteListFlatFileRepairService(WhiteListFlatFileSetupRefresher refresher, WhiteListFlatFileDailyRefreshOptions options,
        TimeProvider timeProvider, IOpenUrzednikLogger logger)
    {
        _refresher = refresher;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Subscribes to the setup's hot store before the host goes on starting; a store that reports no damage leaves nothing to run.</summary>
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _source = _refresher.GetStore() as IWhiteListFlatFileDamageSource;
        if (_source is null)
            return Task.CompletedTask;

        _source.DayDamaged += OnDayDamaged;
        return base.StartAsync(cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        if (_source is not null)
            _source.DayDamaged -= OnDayDamaged;

        return base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: the wait or the repair in progress was cancelled, and the hot store keeps the day it had (one that
            // can't replace a day in one swap may have deleted it already).
        }
    }

    // On the thread of the lookup that found the damage (IWhiteListFlatFileDamageSource.DayDamaged): only queues the day.
    private void OnDayDamaged(object? sender, WhiteListFlatFileDayDamagedEventArgs e)
    {
        var day = DateOnly.FromDateTime(e.Day);
        lock (_pending)
        {
            foreach (var pending in _pending)
            {
                if (pending.Day == day)
                    return;
            }

            _pending.Add(new PendingDay(day));
            // The signal carries no value: `default`, not a literal, so that no mutant of it is equivalent (ADR-0028).
            _reported.TrySetResult(default);
        }
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Task reported;
            PendingDay? next;
            lock (_pending)
            {
                if (_reported.Task.IsCompleted)
                    _reported = NewSignal();
                reported = _reported.Task;
                next = Earliest();
            }

            var wait = next is null ? Timeout.InfiniteTimeSpan : RefreshSchedule.NextWait(next.Next, _timeProvider.GetUtcNow());
            if (next is not null && wait == TimeSpan.Zero)
                await AttemptAsync(next, stoppingToken).ConfigureAwait(false);
            else
                await WaitAsync(reported, wait, stoppingToken).ConfigureAwait(false);
        }
    }

    // The queued day whose next attempt is due first, the one reported first among equals; null when no day is queued. Under the lock.
    private PendingDay? Earliest()
    {
        PendingDay? earliest = null;
        foreach (var pending in _pending)
        {
            if (earliest is null || pending.Next < earliest.Next)
                earliest = pending;
        }

        return earliest;
    }

    // Waits for a new report, at most `wait`: then a repair is due, or the clock is read again (RefreshSchedule.NextWait).
    private async Task WaitAsync(Task reported, TimeSpan wait, CancellationToken stoppingToken)
    {
        try
        {
            await reported.WaitAsync(wait, _timeProvider, stoppingToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // No day was reported meanwhile: the caller looks at the queue and the clock again.
        }
    }

    // One attempt: the day leaves the queue when it is repaired or gone, or after its last attempt; otherwise it waits for the next one.
    private async Task AttemptAsync(PendingDay pending, CancellationToken stoppingToken)
    {
        pending.Attempts++;
        try
        {
            var result = await _refresher.RunAsync(static (refresher, day, cancellationToken) => refresher.RepairAsync(day, cancellationToken),
                pending.Day, stoppingToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                Forget(pending);
                LogSucceeded(pending, result.Value);
            }
            else if (IsGone(result.Errors[0]))
            {
                Forget(pending);
                LogIfMissing(pending);
            }
            else
            {
                AttemptFailed(pending, result.Errors);
            }
        }
        catch (IOException exception)
        {
            FileSystemFailed(pending, exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            FileSystemFailed(pending, exception);
        }
    }

    // The hot store no longer has the day (the retention policy or the app deleted it, or a failed attempt lost it), so there is nothing
    // to repair. The ministry's 404
    // for a day without an archive (not published, or expired) is an HttpNotFoundError: the damaged day is still there, and is tried again.
    private static bool IsGone(OpenUrzednikError error) => error is NotFoundError and not HttpNotFoundError;

    // A day gone at the first attempt was deleted by someone else, and is dropped quietly. After a failed attempt it may be that attempt
    // that lost it (a swap whose old file couldn't be put back, or an import that failed after the delete), and the failure's entry
    // announced another attempt.
    private void LogIfMissing(PendingDay pending)
    {
        if (pending.Attempts == 1)
            return;

        _logger.Log(OpenUrzednikLogLevel.Warning, RepairDayMissing, null,
            "MF White List flat file repair of {date} ended on attempt {attempt}: the day is missing from the hot store; a refresh or a restore brings it back",
            "date", pending.Day.ToIso8601String(), "attempt", pending.Attempts);
    }

    private void AttemptFailed(PendingDay pending, IReadOnlyList<OpenUrzednikError> errors)
    {
        var next = NextAfterFailure(pending.Attempts, RefreshSchedule.RetryAfter(errors));
        _logger.Log(OpenUrzednikLogLevel.Warning, RepairAttemptFailed, null,
            "MF White List flat file repair of {date} failed on attempt {attempt}: {code}; next attempt at {nextAttempt}",
            [
                new("date", pending.Day.ToIso8601String()), new("attempt", pending.Attempts), new("code", errors[0].Code),
                new("nextAttempt", FormatNext(next)),
            ]);
        Settle(pending, next);
    }

    private void FileSystemFailed(PendingDay pending, Exception exception)
    {
        var next = NextAfterFailure(pending.Attempts, retryAfter: null);
        _logger.Log(OpenUrzednikLogLevel.Warning, RepairFileSystemFailed, exception,
            "MF White List flat file repair of {date} failed on attempt {attempt} on the local file system; next attempt at {nextAttempt}",
            "date", pending.Day.ToIso8601String(), "attempt", pending.Attempts, "nextAttempt", FormatNext(next));
        Settle(pending, next);
    }

    // The instant of the next attempt after a failed one, as the daily refresh retries; null once the day's attempts are used up.
    private DateTimeOffset? NextAfterFailure(int attempt, TimeSpan? retryAfter)
    {
        if (attempt >= _options.MaxRefreshAttempts)
            return null;

        var nextDay = RefreshSchedule.DayInstant(WarsawCalendar.Today(_timeProvider).AddDays(1), _options.RefreshTime);
        return RefreshSchedule.RetryInstant(_timeProvider.GetUtcNow(), RefreshSchedule.RetryDelay(_options, attempt), retryAfter, nextDay);
    }

    // After the failure's own entry: the day waits for its next attempt, or is given up.
    private void Settle(PendingDay pending, DateTimeOffset? next)
    {
        if (next.HasValue)
        {
            pending.Next = next.GetValueOrDefault();
            return;
        }

        Forget(pending);
        _logger.Log(OpenUrzednikLogLevel.Error, RepairGaveUp, null,
            "MF White List flat file repair of {date} gave up after {attempts} attempts; the day isn't repaired",
            "date", pending.Day.ToIso8601String(), "attempts", pending.Attempts);
    }

    // Before the entry that ends the day's repair, so a report after that entry queues the day again.
    private void Forget(PendingDay pending)
    {
        lock (_pending)
            _pending.Remove(pending);
    }

    private void LogSucceeded(PendingDay pending, WhiteListFlatFileRefreshResult result)
    {
        var info = result.Day;
        _logger.Log(OpenUrzednikLogLevel.Information, RepairSucceeded, null,
            "MF White List flat file repair of {date} succeeded on attempt {attempt}: the day came from {source}, with {activeCount} active and {exemptCount} exempt entries",
            [
                new("date", pending.Day.ToIso8601String()), new("attempt", pending.Attempts), new("source", RefreshLogValues.SourceName(result.Source)),
                new("activeCount", info.ActiveCount), new("exemptCount", info.ExemptCount),
            ]);
    }

    private static string FormatNext(DateTimeOffset? next) => next.HasValue ? RefreshLogValues.FormatInstant(next.GetValueOrDefault()) : "none";

    // Completed under the lock of the queue by a lookup's thread: the service goes on elsewhere.
    private static TaskCompletionSource<bool> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A damaged day to repair. Only the service's own loop changes it; the reports read only the day.</summary>
    private sealed class PendingDay(DateOnly day)
    {
        internal DateOnly Day { get; } = day;

        /// <summary>The attempts made so far.</summary>
        internal int Attempts { get; set; }

        /// <summary>When the next attempt is due; at once for a new report.</summary>
        internal DateTimeOffset Next { get; set; } = DateTimeOffset.MinValue;
    }
}
