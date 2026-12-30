using System.Reflection;

using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Data;

using PolishOpenData.BialaLista.Offline;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>
/// PolishOpenData.BialaLista.Offline (#465) as the comparison sets it up: its public constructor with a data directory of the comparison's
/// own (its clean-up deletes any <c>yyyyMMdd.*</c> file there outside its 30-day window), the clock on the data set's day, and an
/// <see cref="HttpClient"/> that reaches only the local server (<see cref="LoopbackHandler"/>).
/// </summary>
internal static class OfflineLibrary
{
    /// <summary>The library's version, from its assembly's informational version without the commit.</summary>
    internal static string Version { get; } = ReadVersion();

    /// <summary>Where the check benchmarks keep the library's index of the day between runs: built by the first, opened by the others.</summary>
    internal static string IndexDirectory(DataSet data) => Path.Join(data.Directory, "thirdparty", "PolishOpenData.BialaLista.Offline-" + Version);

    /// <summary>A client of the library over <paramref name="http"/>, keeping its index in <paramref name="dataDirectory"/>.</summary>
    internal static VatWhitelistOffline Create(HttpClient http, string dataDirectory, DataSet data)
        => new(http, new VatWhitelistOfflineOptions { DataDirectory = dataDirectory }, new FixedTimeProvider(data.Day));

    /// <summary>
    /// An <see cref="HttpClient"/> that serves the day's archive from <paramref name="payload"/> (null: refuses every request), without a
    /// timeout, as the library asks of the client it's given.
    /// </summary>
    internal static HttpClient CreateHttpClient(Uri? payload, DataSet data)
    {
        var handler = new LoopbackHandler(payload, data.Day);
        return new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>The library's answer in the comparison's form (<see cref="ComparisonSet.Answer"/>).</summary>
    internal static string Answer(VatWhitelistOfflineCheck check)
        => ComparisonSet.Answer(check.Status != VatWhitelistOfflineStatus.NotFound, check.Status == VatWhitelistOfflineStatus.Exempt, check.MatchedVirtualAccountMask);

    /// <summary>Stops the run when a prepared index holds other counts than the data set's.</summary>
    internal static void CheckPrepared(VatWhitelistFileInfo info, DataSet data)
    {
        if (info.FileDate != data.Day || info.ActiveCount != data.ActiveCount || info.ExemptCount != data.ExemptCount || info.MaskCount != data.MaskCount)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"The library prepared other counts than the data set's ({info.ActiveCount} active, {info.ExemptCount} exempt, {info.MaskCount} masks)."));
        }
    }

    private static string ReadVersion()
    {
        var assembly = typeof(VatWhitelistOffline).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
        var commit = version.IndexOf('+', StringComparison.Ordinal);
        return commit < 0 ? version : version.Substring(0, commit);
    }
}
