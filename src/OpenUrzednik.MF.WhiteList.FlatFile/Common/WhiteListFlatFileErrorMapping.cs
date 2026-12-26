using System.Globalization;
using System.Net;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Turns the flat-file host's answers that mean more than their status into the provider's error types (ADR-0027): a 404 of a day that
/// isn't published yet or is older than the ministry keeps, and the download limit (429). Every other status falls back to the shared
/// layer's default mapping.
/// </summary>
/// <remarks>
/// A 404 is read by the requested day <c>d</c> and today <c>t</c> in Warsaw: <c>d ≥ t</c> is
/// <see cref="WhiteListFlatFileNotPublishedError"/>, <c>d &lt; t − 30</c> days <see cref="WhiteListFlatFileExpiredError"/>, and a day in
/// between (which the ministry should still have) the default <c>HttpNotFoundError</c>. The requested day is the archive's name at the
/// end of <see cref="ErrorResponseContext.RequestPath"/>, the URI the executor sent (<c>…/yyyyMMdd.7z</c>), so the mapping needs no state
/// per request.
/// </remarks>
internal static class WhiteListFlatFileErrorMapping
{
    /// <summary>How many days back the ministry keeps the archives (point 14 of the specification).</summary>
    internal const int RetentionDays = 30;

    internal const string ArchiveExtension = ".7z";

    // "yyyyMMdd.7z"
    private const int DateLength = 8;
    private const int NameLength = DateLength + 3;

    private const HttpStatusCode TooManyRequests = (HttpStatusCode)429;

    private static readonly Task<OpenUrzednikError?> DefaultMapping = Task.FromResult<OpenUrzednikError?>(null);

    /// <summary>
    /// Maps a non-success response; <see langword="null"/> for a response the shared default mapping handles.
    /// </summary>
    /// <param name="context">The response.</param>
    /// <param name="timeProvider">The client's clock, for "today" in Warsaw and the midnight estimate of a 429 without <c>Retry-After</c>.</param>
    internal static Task<OpenUrzednikError?> MapAsync(ErrorResponseContext context, TimeProvider timeProvider)
    {
        var statusCode = context.StatusCode;
        if (statusCode == HttpStatusCode.NotFound)
            return Task.FromResult(MapNotFound(context, timeProvider));

        if (statusCode == TooManyRequests)
        {
            // The ministry documents no Retry-After; downloads over the limit are blocked until about midnight (point 7, ADR-0023).
            var retryAfter = context.RetryAfter;
            return Task.FromResult<OpenUrzednikError?>(new WhiteListFlatFileRateLimitExceededError(
                $"MF White List flat file download limit hit on {context.RequestPath}.", retryAfter ?? WarsawCalendar.UntilNextMidnight(timeProvider),
                statusCode, retryAfterEstimated: retryAfter is null));
        }

        return DefaultMapping;
    }

    private static OpenUrzednikError? MapNotFound(ErrorResponseContext context, TimeProvider timeProvider)
    {
        var path = context.RequestPath;
        // In its own statement, not in the condition, so that mutation testing checks the condition (ADR-0028).
        var requested = TryGetRequestedDay(path, out var day);
        if (!requested)
            return null;

        var today = WarsawCalendar.Today(timeProvider);
        if (day.DayNumber >= today.DayNumber)
        {
            return new WhiteListFlatFileNotPublishedError(
                $"The MF White List flat file of {day.ToIso8601String()} isn't published yet: {path} was not found.", context.StatusCode, day.ToPublicDate());
        }

        if (day.DayNumber < today.DayNumber - RetentionDays)
        {
            return new WhiteListFlatFileExpiredError(
                $"The MF White List flat file of {day.ToIso8601String()} is older than the {RetentionDays} days the ministry keeps: {path} was not found.",
                context.StatusCode, day.ToPublicDate());
        }

        return null;
    }

    // "…yyyyMMdd.7z" with a valid date.
    private static bool TryGetRequestedDay(string path, out DateOnly day)
    {
        day = default;
        var length = path.Length;
        if (length < NameLength || !path.EndsWith(ArchiveExtension, StringComparison.Ordinal))
            return false;

        // The parse in its own statement: inside the condition, a mutant that skips it leaves number unassigned (/stryker section 5).
        var parsed = int.TryParse(path.AsSpan(length - NameLength, DateLength), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return parsed && DayDate.TryFromNumber(number, out day);
    }
}
