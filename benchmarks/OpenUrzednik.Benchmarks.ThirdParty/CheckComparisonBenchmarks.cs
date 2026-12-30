using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Components;

using PolishOpenData;
using PolishOpenData.BialaLista.Offline;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>
/// PolishOpenData.BialaLista.Offline's side of the library comparison (#465): <c>CheckAsync</c> and <c>CheckManyAsync</c> on the checks
/// <c>pairs</c> picked from the data set's day (<see cref="ComparisonSet"/>), with the same class and method names as the package's
/// side in OpenUrzednik.Benchmarks, so <c>compare.py</c> pairs the two runs case by case. The library's index of the day is built once,
/// from the data set's <c>.7z</c> over loopback, and kept for later runs (<see cref="OfflineLibrary.IndexDirectory"/>).
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ComparisonConfig))]
public class CheckComparisonBenchmarks : DataBenchmark, IDisposable
{
    private HttpClient? _http;
    private VatWhitelistOffline? _client;
    private DateOnly _day;
    private (Nip Nip, Nrb Account) _listed;
    private (Nip Nip, Nrb Account) _missAtMaskedBank;
    private (Nip Nip, Nrb Account) _virtualHit;
    private (Nip Nip, Nrb Account)[] _batch = [];

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        var set = ComparisonSet.Read(Data);
        _day = Data.Day;
        var directory = OfflineLibrary.IndexDirectory(Data);
        if (!File.Exists(Path.Join(directory, Data.DayName + ".wlidx")))
            PrepareIndex(directory);

        // The index is there, so nothing may download: the client gets an HttpClient that refuses every request.
        _http?.Dispose();
        _http = OfflineLibrary.CreateHttpClient(payload: null, Data);
        _client?.Dispose();
        _client = OfflineLibrary.Create(_http, directory, Data);
        foreach (var check in set.Cases)
        {
            var pair = Pair(check);
            ComparisonSet.Expect(check, OfflineLibrary.Answer(_client.CheckAsync(pair.Nip, pair.Account, _day).GetAwaiter().GetResult()),
                "PolishOpenData.BialaLista.Offline " + OfflineLibrary.Version);
        }

        _listed = Pair(set.Listed);
        _missAtMaskedBank = Pair(set.MissAtMaskedBank);
        _virtualHit = Pair(set.VirtualHit);
        _batch = set.Batch().Select(Pair).ToArray();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        CloseData();
    }

    [Benchmark]
    public VatWhitelistOfflineCheck CheckListed() => _client!.CheckAsync(_listed.Nip, _listed.Account, _day).GetAwaiter().GetResult();

    [Benchmark]
    public VatWhitelistOfflineCheck CheckMissAtMaskedBank()
        => _client!.CheckAsync(_missAtMaskedBank.Nip, _missAtMaskedBank.Account, _day).GetAwaiter().GetResult();

    [Benchmark]
    public VatWhitelistOfflineCheck CheckVirtualHit() => _client!.CheckAsync(_virtualHit.Nip, _virtualHit.Account, _day).GetAwaiter().GetResult();

    /// <summary><see cref="ComparisonSet.BatchSize"/> checks in one <c>CheckManyAsync</c> call, which spreads them with <c>Parallel.For</c>.</summary>
    [Benchmark(OperationsPerInvoke = ComparisonSet.BatchSize)]
    public IReadOnlyList<VatWhitelistOfflineCheck> CheckMany() => _client!.CheckManyAsync(_batch, _day).GetAwaiter().GetResult();

    /// <summary>Disposes the client and the <see cref="HttpClient"/> (idempotent); the global cleanup calls it.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Disposes what the class owns.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        _client?.Dispose();
        _client = null;
        _http?.Dispose();
        _http = null;
    }

    private static (Nip Nip, Nrb Account) Pair(ComparisonCase check) => (Nip.Parse(check.Nip), Nrb.Parse(check.Account));

    // The first run on a data set builds the library's index of the day from the data set's .7z, served over loopback.
    private void PrepareIndex(string directory)
    {
        Console.WriteLine("// Building PolishOpenData.BialaLista.Offline's index of the day in " + directory);
        using var server = new LocalFileServer(File.ReadAllBytes(Data.ArchivePath));
        using var http = OfflineLibrary.CreateHttpClient(server.PayloadAddress, Data);
        using var client = OfflineLibrary.Create(http, directory, Data);
        OfflineLibrary.CheckPrepared(client.PrepareAsync(_day).GetAwaiter().GetResult(), Data);
    }
}
