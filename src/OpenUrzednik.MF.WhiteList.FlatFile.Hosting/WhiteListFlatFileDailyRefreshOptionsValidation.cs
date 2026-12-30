using System.Globalization;

using Microsoft.Extensions.Options;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// Checks the daily refresh options of each setup (the default one and each key's), so invalid settings fail when the host starts. The
/// schedule relies on these limits: a retry delay of at least a minute and a maximum of at most a day keep every wait short enough for a
/// timer and the doubling free of overflow.
/// </summary>
internal sealed class WhiteListFlatFileDailyRefreshOptionsValidation : IValidateOptions<WhiteListFlatFileDailyRefreshOptions>
{
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);
    private static readonly TimeSpan MinRetryDelay = TimeSpan.FromMinutes(1);

    public ValidateOptionsResult Validate(string? name, WhiteListFlatFileDailyRefreshOptions options)
    {
        var failure = Check(options);
        return failure is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failure);
    }

    // The first invalid setting, as the other options' checks report it; null when every setting is valid.
    private static string? Check(WhiteListFlatFileDailyRefreshOptions options)
    {
        var refreshTime = options.RefreshTime;
        if (refreshTime < TimeSpan.Zero || refreshTime >= OneDay)
            return $"Invalid MF White List flat file daily refresh time: {Format(refreshTime)}. It must be at least 00:00:00 and less than 1.00:00:00.";

        var maxRetryDelay = options.MaxRetryDelay;
        if (maxRetryDelay > OneDay)
            return $"Invalid MF White List flat file daily refresh maximum retry delay: {Format(maxRetryDelay)}. It must be at most 1.00:00:00.";

        var retryDelay = options.RetryDelay;
        if (retryDelay < MinRetryDelay || retryDelay > maxRetryDelay)
        {
            return $"Invalid MF White List flat file daily refresh retry delay: {Format(retryDelay)}. It must be at least 00:01:00 and at most the maximum retry delay ({Format(maxRetryDelay)}).";
        }

        var maxRefreshAttempts = options.MaxRefreshAttempts;
        if (maxRefreshAttempts < 1)
            return $"Invalid MF White List flat file daily refresh attempts: {maxRefreshAttempts.ToString(CultureInfo.InvariantCulture)}. It must be at least 1.";

        return null;
    }

    private static string Format(TimeSpan value) => value.ToString("c", CultureInfo.InvariantCulture);
}
