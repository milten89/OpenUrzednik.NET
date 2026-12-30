namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Settings of the daily refresh (<c>AddOpenUrzednikMFWhiteListFlatFileDailyRefresh</c>): when each day's first attempt runs and how
/// failed attempts are retried. Every property is optional; with none set, the defaults below apply.
/// </summary>
/// <remarks>
/// Invalid settings throw an <c>OptionsValidationException</c> when the host starts. Minor versions may add options; each new one is
/// optional and keeps today's behaviour when unset (ADR-0029).
/// </remarks>
public sealed class WhiteListFlatFileDailyRefreshOptions
{
    /// <summary>
    /// The time of day, in Warsaw time, of each day's first attempt: the ministry publishes the day's file after midnight. 00:05 by
    /// default; at least 00:00 and less than 24 hours. A time the clocks skip when daylight saving time starts (02:00–02:59 on the last
    /// Sunday of March) runs one hour later; a time repeated when it ends (02:00–02:59 on the last Sunday of October) runs once, at its
    /// second occurrence (standard time).
    /// </summary>
    public TimeSpan RefreshTime { get; set; } = new(0, 5, 0);

    /// <summary>
    /// The wait after a day's first failed attempt, doubled after each further failure up to <see cref="MaxRetryDelay"/>. A longer wait
    /// the server asks for (a rate limit's <c>Retry-After</c>) is kept, and no wait goes past the next day's
    /// <see cref="RefreshTime"/>. 5 minutes by default; at least 1 minute and at most <see cref="MaxRetryDelay"/>.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The cap of the doubled <see cref="RetryDelay"/>. A longer wait the server asks for (a rate limit's <c>Retry-After</c>) is still
    /// kept, up to the next day's <see cref="RefreshTime"/>. 1 hour by default; at most 1 day.
    /// </summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// The most attempts per day, the first one included. After the last one fails, the refresh logs an error and waits for the next
    /// day's <see cref="RefreshTime"/>. 12 by default; at least 1.
    /// </summary>
    public int MaxRefreshAttempts { get; set; } = 12;
}
