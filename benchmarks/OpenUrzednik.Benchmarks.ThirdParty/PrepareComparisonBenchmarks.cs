using System.Globalization;

using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Comparison;
using OpenUrzednik.Benchmarks.Components;

using PolishOpenData.BialaLista.Offline;

namespace OpenUrzednik.Benchmarks.ThirdParty;

/// <summary>
/// PolishOpenData.BialaLista.Offline's side of the library comparison's prepare (#465): <c>PrepareAsync</c> of the data set's day into an
/// empty data directory, which downloads the <c>.7z</c>, checks and decodes it and writes the index. The download comes from
/// <see cref="LocalFileServer"/> over loopback (<see cref="LoopbackHandler"/>), never the ministry's host. One prepare per iteration,
/// each into a new folder, which the iteration's cleanup checks and deletes. The package's side is the class of the same name in
/// OpenUrzednik.Benchmarks.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(ComparisonConfig))]
public class PrepareComparisonBenchmarks : DataBenchmark, IDisposable
{
    private LocalFileServer? _server;
    private HttpClient? _http;
    private string _folder = "";
    private int _iteration;
    private VatWhitelistOffline? _client;
    private VatWhitelistFileInfo? _prepared;

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (!Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");

        DeleteWorkFolders();
        _server?.Dispose();
        _server = new LocalFileServer(File.ReadAllBytes(Data.ArchivePath));
        _http?.Dispose();
        _http = OfflineLibrary.CreateHttpClient(_server.PayloadAddress, Data);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        CloseData();
    }

    [IterationSetup]
    public void BeforePrepare()
    {
        _folder = Path.Join(Work, "prepare-" + (++_iteration).ToString(CultureInfo.InvariantCulture));
        _client?.Dispose();
        _client = OfflineLibrary.Create(_http!, _folder, Data);
    }

    [Benchmark]
    public VatWhitelistFileInfo Prepare() => _prepared = _client!.PrepareAsync(Data.Day).GetAwaiter().GetResult();

    [IterationCleanup]
    public void AfterPrepare()
    {
        if (_prepared is not null)
            OfflineLibrary.CheckPrepared(_prepared, Data);
        _prepared = null;
        _client?.Dispose();
        _client = null;
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Disposes the server, the <see cref="HttpClient"/> and an iteration's client (idempotent); the global cleanup calls it. A
    /// folder a failed iteration leaves goes in the next run's global setup.</summary>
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
        _server?.Dispose();
        _server = null;
    }
}
