using System.Globalization;

using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// The package's side of the library comparison's prepare (#465), per profile (<see cref="Profile"/>, <see cref="PackageSide"/>):
/// <see cref="WhiteListFlatFileRefresher.RefreshAsync(DateTime, CancellationToken)"/> of the data set's day into an empty disk store, with
/// no archive store, so it downloads the <c>.7z</c>, decodes and checks it, and imports the day file: what the other library's
/// <c>PrepareAsync</c> does from download to index. The download comes from <see cref="LocalFileServer"/> over loopback
/// (<see cref="LoopbackHandler"/>), never the ministry's host. One prepare per iteration, each into a new folder, which the iteration's
/// cleanup checks and deletes.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class PrepareComparisonBenchmarks : DataBenchmark, IDisposable
{
    private LocalFileServer? _server;
    private HttpClient? _http;
    private TimeProvider _clock = TimeProvider.System;
    private string _folder = "";
    private int _iteration;
    private WhiteListFlatFileDiskStore? _store;
    private WhiteListFlatFileRefresher? _refresher;

    [ParamsSource(nameof(Profiles))]
    public WhiteListFlatFileProfile Profile { get; set; }

    public static IEnumerable<WhiteListFlatFileProfile> Profiles => PackageSide.Profiles;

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
        _http = LoopbackHandler.CreateClient(_server.PayloadAddress, Data.Day);
        _clock = new FixedTimeProvider(Data.Day);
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
        _store?.Dispose();
        _store = PackageSide.OpenStore(_folder, Profile);
        _refresher = PackageSide.Refresher(_http!, _store, _folder, Profile, _clock);
    }

    [Benchmark]
    public WhiteListFlatFileRefreshResult Prepare()
    {
        var result = _refresher!.RefreshAsync(Data.Day.ToPublicDate()).GetAwaiter().GetResult();
        Verifier.Expect(result.IsSuccess, "the refresh failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        return result.Value;
    }

    [IterationCleanup]
    public void AfterPrepare()
    {
        if (_store is not null)
        {
            var info = _store.GetDayAsync(Data.Day.ToPublicDate()).GetAwaiter().GetResult();
            Verifier.Expect(info.IsSuccess, "the prepared store has no day: " + (info.IsFailure ? info.Errors[0].Message : ""));
            Verifier.Expect(info.Value.ActiveCount == Data.ActiveCount && info.Value.ExemptCount == Data.ExemptCount && info.Value.Masks.Count == Data.MaskCount,
                "the prepared store holds other counts than the data set's");
        }

        _refresher = null;
        _store?.Dispose();
        _store = null;
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>Disposes the server, the <see cref="HttpClient"/> and an iteration's store (idempotent); the global cleanup calls it. A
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
        _store?.Dispose();
        _store = null;
        _http?.Dispose();
        _http = null;
        _server?.Dispose();
        _server = null;
    }
}
