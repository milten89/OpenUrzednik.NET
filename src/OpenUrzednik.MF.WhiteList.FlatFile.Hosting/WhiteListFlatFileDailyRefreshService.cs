using System.Globalization;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// Refreshes the flat file of one setup (the default one or a key's) once a day: the first attempt at the options' refresh time in
/// Warsaw, or at once when the service starts later in the day; retries with a doubling delay after a failure, up to the options' number
/// of attempts; then waits for the next day. It waits at most an hour at a time, then reads the clock and the Warsaw date again. Each
/// attempt resolves the setup's <see cref="IWhiteListFlatFileRefresher"/> in a scope of its own and refreshes the Warsaw date the attempt
/// belongs to.
/// </summary>
/// <remarks>
/// A returned error and a local file-system failure (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>, ADR-0027) are
/// logged and retried. Any other exception ends the service, and the host handles it as its <c>BackgroundServiceExceptionBehavior</c>
/// says (by default it stops). Stopping the host cancels the wait or the attempt in progress and ends the service quietly.
/// </remarks>
internal sealed class WhiteListFlatFileDailyRefreshService : BackgroundService
{
    private static readonly OpenUrzednikEventId RefreshSucceeded =
        new(WhiteListFlatFileLogEvents.RefreshSucceeded, nameof(WhiteListFlatFileLogEvents.RefreshSucceeded));

    private static readonly OpenUrzednikEventId RefreshAttemptFailed =
        new(WhiteListFlatFileLogEvents.RefreshAttemptFailed, nameof(WhiteListFlatFileLogEvents.RefreshAttemptFailed));

    private static readonly OpenUrzednikEventId RefreshFileSystemFailed =
        new(WhiteListFlatFileLogEvents.RefreshFileSystemFailed, nameof(WhiteListFlatFileLogEvents.RefreshFileSystemFailed));

    private static readonly OpenUrzednikEventId RefreshGaveUp =
        new(WhiteListFlatFileLogEvents.RefreshGaveUp, nameof(WhiteListFlatFileLogEvents.RefreshGaveUp));

    // The longest single wait: the service reads the clock and the Warsaw date again at least once an hour, so a clock set back or
    // forward is picked up within an hour (a timer counts elapsed time, not the clock's), and no wait exceeds a timer's range however
    // far the clock is set back.
    private static readonly TimeSpan MaxWait = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly string? _serviceKey;
    private readonly WhiteListFlatFileDailyRefreshOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IOpenUrzednikLogger _logger;

    /// <summary>Creates the service of one setup.</summary>
    /// <param name="scopeFactory">Creates the scope of each attempt.</param>
    /// <param name="serviceKey">The setup's key; <see langword="null"/> for the default setup.</param>
    /// <param name="options">The setup's validated options.</param>
    /// <param name="timeProvider">The clock and the timers of the schedule.</param>
    /// <param name="logger">The service's logger.</param>
    internal WhiteListFlatFileDailyRefreshService(IServiceScopeFactory scopeFactory, string? serviceKey, WhiteListFlatFileDailyRefreshOptions options,
        TimeProvider timeProvider, IOpenUrzednikLogger logger)
    {
        _scopeFactory = scopeFactory;
        _serviceKey = serviceKey;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: the wait or the attempt in progress was cancelled, and the stores keep what they had.
        }
    }

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        // The first pass finds a new date, so it schedules today's first attempt: at once when its time has passed.
        var day = default(DateOnly);
        var next = DateTimeOffset.MinValue;
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            var today = WarsawCalendar.Today(_timeProvider);
            if (today != day)
            {
                // A new Warsaw date (also after the clock is set back or forward): its attempts start from the first one, at the day's
                // refresh time.
                day = today;
                failures = 0;
                next = RefreshSchedule.DayInstant(day, _options.RefreshTime);
            }

            var remaining = next - _timeProvider.GetUtcNow();
            if (remaining > TimeSpan.Zero)
            {
                await DelayAsync(RoundUpToMilliseconds(Math.Min(remaining.Ticks, MaxWait.Ticks)), stoppingToken).ConfigureAwait(false);
                continue;
            }

            failures++;
            next = await AttemptAsync(day, failures, stoppingToken).ConfigureAwait(false);
        }
    }

    // One attempt for the day; returns the instant of the next one: the next day's first attempt after a success or the last failure,
    // else the retry.
    private async Task<DateTimeOffset> AttemptAsync(DateOnly day, int attempt, CancellationToken stoppingToken)
    {
        var nextDay = RefreshSchedule.DayInstant(day.AddDays(1), _options.RefreshTime);
        try
        {
            var result = await RefreshAsync(day, stoppingToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                LogSucceeded(day, attempt, result.Value);
                return nextDay;
            }

            var error = result.Errors[0];
            var next = NextAfterFailure(attempt, (error as RateLimitExceededError)?.RetryAfter, nextDay);
            _logger.Log(OpenUrzednikLogLevel.Warning, RefreshAttemptFailed, null,
                "MF White List flat file daily refresh of {date} failed on attempt {attempt}: {code}; next attempt at {nextAttempt}",
                [
                    new("date", day.ToIso8601String()), new("attempt", attempt), new("code", error.Code),
                    new("nextAttempt", FormatInstant(next)),
                ]);
            LogIfGaveUp(day, attempt, nextDay);
            return next;
        }
        catch (IOException exception)
        {
            return FileSystemFailed(day, attempt, exception, nextDay);
        }
        catch (UnauthorizedAccessException exception)
        {
            return FileSystemFailed(day, attempt, exception, nextDay);
        }
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(DateOnly day, CancellationToken cancellationToken)
    {
        // A scope per attempt, as the refresher is transient (a client of IHttpClientFactory); it disposes what the attempt resolved.
        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var services = scope.ServiceProvider;
            var refresher = _serviceKey is null
                ? services.GetRequiredService<IWhiteListFlatFileRefresher>()
                : services.GetRequiredKeyedService<IWhiteListFlatFileRefresher>(_serviceKey);
            return await refresher.RefreshAsync(day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        }
    }

    private DateTimeOffset FileSystemFailed(DateOnly day, int attempt, Exception exception, DateTimeOffset nextDay)
    {
        var next = NextAfterFailure(attempt, retryAfter: null, nextDay);
        _logger.Log(OpenUrzednikLogLevel.Warning, RefreshFileSystemFailed, exception,
            "MF White List flat file daily refresh of {date} failed on attempt {attempt} on the local file system; next attempt at {nextAttempt}",
            "date", day.ToIso8601String(), "attempt", attempt, "nextAttempt", FormatInstant(next));
        LogIfGaveUp(day, attempt, nextDay);
        return next;
    }

    // The instant after a failed attempt: the retry, or the next day's first attempt once the day's attempts are used up.
    private DateTimeOffset NextAfterFailure(int attempt, TimeSpan? retryAfter, DateTimeOffset nextDay)
        => attempt < _options.MaxRefreshAttempts
            ? RefreshSchedule.RetryInstant(_timeProvider.GetUtcNow(), RefreshSchedule.RetryDelay(_options, attempt), retryAfter, nextDay)
            : nextDay;

    // After the failure's own entry, an error when it was the day's last attempt.
    private void LogIfGaveUp(DateOnly day, int attempt, DateTimeOffset nextDay)
    {
        if (attempt < _options.MaxRefreshAttempts)
            return;

        _logger.Log(OpenUrzednikLogLevel.Error, RefreshGaveUp, null,
            "MF White List flat file daily refresh of {date} gave up after {attempts} attempts; next attempt at {nextAttempt}",
            "date", day.ToIso8601String(), "attempts", attempt, "nextAttempt", FormatInstant(nextDay));
    }

    private void LogSucceeded(DateOnly day, int attempt, WhiteListFlatFileRefreshResult result)
    {
        var info = result.Day;
        _logger.Log(OpenUrzednikLogLevel.Information, RefreshSucceeded, null,
            "MF White List flat file daily refresh of {date} succeeded on attempt {attempt}: the day came from {source}, with {activeCount} active and {exemptCount} exempt entries; {deletedDays} days deleted",
            [
                new("date", day.ToIso8601String()), new("attempt", attempt), new("source", SourceName(result.Source)),
                new("activeCount", info.ActiveCount), new("exemptCount", info.ExemptCount), new("deletedDays", result.DeletedDays.Count),
            ]);
    }

    // The names the flat-file package's own events use for where a day came from.
    private static string SourceName(WhiteListFlatFileRefreshSource source) => source switch
    {
        WhiteListFlatFileRefreshSource.HotStore => "hot_store",
        WhiteListFlatFileRefreshSource.Archive => "archive",
        WhiteListFlatFileRefreshSource.Download => "download",
        WhiteListFlatFileRefreshSource.PreviousArchive => "previous_archive",
        WhiteListFlatFileRefreshSource.MinistryArchive => "ministry_archive",
        _ => "unknown",
    };

    private static string FormatInstant(DateTimeOffset instant)
        => instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    // Timers count whole milliseconds (Task.Delay truncates the rest), so a wait shorter than a millisecond would be no wait at all.
    private static TimeSpan RoundUpToMilliseconds(long ticks)
        => TimeSpan.FromTicks((ticks + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond);

    private Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
#if NET
        => Task.Delay(delay, _timeProvider, cancellationToken);
#else
        => _timeProvider.Delay(delay, cancellationToken);
#endif
}
