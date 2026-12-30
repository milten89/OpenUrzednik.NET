using System.Reflection;

using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Data;

using PolishOpenData;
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

    /// <summary>The library's name and version, for messages and tables.</summary>
    internal static string Name => "PolishOpenData.BialaLista.Offline " + Version;

    /// <summary>Where the check benchmarks keep the library's index of the day between runs: built by the first, opened by the others.</summary>
    internal static string IndexDirectory(DataSet data) => Path.Join(data.Directory, "thirdparty", "PolishOpenData.BialaLista.Offline-" + Version);

    /// <summary>A client of the library over <paramref name="http"/>, keeping its index in <paramref name="dataDirectory"/>.</summary>
    internal static VatWhitelistOffline Create(HttpClient http, string dataDirectory, DataSet data)
        => new(http, new VatWhitelistOfflineOptions { DataDirectory = dataDirectory }, new FixedTimeProvider(data.Day));

    /// <summary>The comparison's <see cref="HttpClient"/> (<see cref="LoopbackHandler.CreateClient"/>) for the data set's day.</summary>
    internal static HttpClient CreateHttpClient(Uri? payload, DataSet data) => LoopbackHandler.CreateClient(payload, data.Day);

    /// <summary>The library's answer in the comparison's form (<see cref="ComparisonSet.Answer"/>).</summary>
    internal static string Answer(VatWhitelistOfflineCheck check)
        => ComparisonSet.Answer(check.Status != VatWhitelistOfflineStatus.NotFound, check.Status == VatWhitelistOfflineStatus.Exempt, check.MatchedVirtualAccountMask);

    /// <summary>The <c>memory</c> command's prepare (<see cref="ComparisonMemory"/>): the day's index in the empty <paramref name="folder"/>.</summary>
    internal static string PrepareInto(string folder, Uri payload, DataSet data)
    {
        using var http = CreateHttpClient(payload, data);
        using var client = Create(http, folder, data);
        CheckPrepared(client.PrepareAsync(data.Day).GetAwaiter().GetResult(), data);
        return folder;
    }

    /// <summary>The <c>memory</c> command's check (<see cref="ComparisonMemory"/>): every pair once, then the batch, on the index in <paramref name="folder"/>.</summary>
    internal static string CheckIn(string folder, DataSet data)
    {
        var set = ComparisonSet.Read(data);
        using var http = CreateHttpClient(payload: null, data);
        using var client = Create(http, folder, data);
        foreach (var check in set.Cases)
            ComparisonSet.Expect(check, Answer(client.CheckAsync(Nip.Parse(check.Nip), Nrb.Parse(check.Account), data.Day).GetAwaiter().GetResult()), Name);
        _ = client.CheckManyAsync(Pairs(set.Batch()), data.Day).GetAwaiter().GetResult();
        return folder;
    }

    /// <summary>The pairs of <paramref name="cases"/>, parsed.</summary>
    internal static (Nip Nip, Nrb Account)[] Pairs(ComparisonCase[] cases)
    {
        var pairs = new (Nip Nip, Nrb Account)[cases.Length];
        for (var i = 0; i < cases.Length; i++)
            pairs[i] = (Nip.Parse(cases[i].Nip), Nrb.Parse(cases[i].Account));
        return pairs;
    }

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
