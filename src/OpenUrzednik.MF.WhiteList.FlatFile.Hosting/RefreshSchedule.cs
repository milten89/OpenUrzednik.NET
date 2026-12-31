namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// The instants of the daily refresh: each day's first attempt and the retries after a failed one. Every value is an absolute instant,
/// so a wait that ends late (a sleeping machine, a busy thread pool) doesn't push the next ones later.
/// </summary>
internal static class RefreshSchedule
{
    // RetryDelay is at least 1 minute (600,000,000 ticks) and MaxRetryDelay at most 1 day (864,000,000,000 ticks), as the options'
    // validation checks: 11 doublings take the smallest delay past the largest maximum (1 minute × 2^11 ≈ 34 hours), and the largest
    // delay doubled 11 times (about 1.8 × 10^15 ticks) is far from overflowing a long.
    private const int MaxDoublings = 11;

    /// <summary>
    /// The instant of <paramref name="refreshTime"/> on <paramref name="day"/>, in Warsaw time. A time the clocks skip when daylight
    /// saving time starts moves one hour later, which is the instant it would have had; a time repeated when it ends gets the standard
    /// offset, its second occurrence.
    /// </summary>
    /// <param name="day">The Warsaw date.</param>
    /// <param name="refreshTime">The time of day, at least zero and less than a day (validated options).</param>
    internal static DateTimeOffset DayInstant(DateOnly day, TimeSpan refreshTime)
    {
        var local = day.ToPublicDate() + refreshTime;
        var instant = WarsawCalendar.ToWarsawOffset(local);

        // HasValue and GetValueOrDefault, not ??: Stryker's mutant of ?? that keeps its left side, a DateTimeOffset?, can't compile.
        return instant.HasValue ? instant.GetValueOrDefault() : WarsawCalendar.ToWarsawOffset(local.AddHours(1)).GetValueOrDefault();
    }

    /// <summary>
    /// The wait after a day's <paramref name="failures"/>-th failed attempt: <see cref="WhiteListFlatFileDailyRefreshOptions.RetryDelay"/>
    /// doubled after each failure before it, at most <see cref="WhiteListFlatFileDailyRefreshOptions.MaxRetryDelay"/>.
    /// </summary>
    /// <param name="options">The validated options.</param>
    /// <param name="failures">The number of failed attempts of the day, at least 1.</param>
    internal static TimeSpan RetryDelay(WhiteListFlatFileDailyRefreshOptions options, int failures)
    {
        var doublings = Math.Min(failures - 1, MaxDoublings);
        return TimeSpan.FromTicks(Math.Min(options.RetryDelay.Ticks << doublings, options.MaxRetryDelay.Ticks));
    }

    /// <summary>
    /// The instant of the next attempt after a failed one at <paramref name="now"/>: after <paramref name="delay"/>, or after the
    /// server's <paramref name="retryAfter"/> when that is longer, but never after <paramref name="nextDayInstant"/>, the next day's
    /// first attempt.
    /// </summary>
    /// <param name="now">The time the attempt failed.</param>
    /// <param name="delay">The wait of <see cref="RetryDelay"/>.</param>
    /// <param name="retryAfter">The wait a rate limit asked for, or <see langword="null"/>.</param>
    /// <param name="nextDayInstant">The next day's first attempt.</param>
    internal static DateTimeOffset RetryInstant(DateTimeOffset now, TimeSpan delay, TimeSpan? retryAfter, DateTimeOffset nextDayInstant)
    {
        // No Retry-After counts as zero, shorter than any delay.
        var wait = Math.Max(delay.Ticks, retryAfter.GetValueOrDefault().Ticks);

        // The shorter of the two durations is added, so a huge Retry-After can't overflow the instant.
        return now + TimeSpan.FromTicks(Math.Min(wait, (nextDayInstant - now).Ticks));
    }
}
