using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>The values that the log entries of the daily refresh and of the repair share.</summary>
internal static class RefreshLogValues
{
    /// <summary>Where a day came from, by the names the flat-file package's own events use.</summary>
    internal static string SourceName(WhiteListFlatFileRefreshSource source) => source switch
    {
        WhiteListFlatFileRefreshSource.HotStore => "hot_store",
        WhiteListFlatFileRefreshSource.Archive => "archive",
        WhiteListFlatFileRefreshSource.Download => "download",
        WhiteListFlatFileRefreshSource.PreviousArchive => "previous_archive",
        WhiteListFlatFileRefreshSource.MinistryArchive => "ministry_archive",
        _ => "unknown",
    };

    /// <summary>An instant in UTC, e.g. <c>2026-12-14T23:05:00Z</c>.</summary>
    internal static string FormatInstant(DateTimeOffset instant)
        => instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
