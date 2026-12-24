using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Alternatives.Archive;
using OpenUrzednik.Benchmarks.Alternatives.Lookup;
using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Alternatives.Profiles;

/// <summary>
/// #464, step 10: one warm lookup in each profile's store (<see cref="ProfileStore"/>; <c>Query</c> as in <c>LookupAlternatives</c>).
/// BenchmarkDotNet shows time and allocations; the <c>profiles</c> scenario adds each store's open time and peak memory, each in a
/// process of its own. A cold page cache (#461's tail) needs the <c>cold</c> scenario's cache drop (Linux).
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ProfileLookupAlternatives : DataBenchmark
{
    private const int Lookups = 256;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private IHashStore? _store;
    private QuerySet? _queries;
    private int _next;

    [Params(LookupQuery.ActiveHit, LookupQuery.Miss, LookupQuery.Candidates24)]
    public LookupQuery Query { get; set; }

    [GlobalSetup(Target = nameof(Baseline))]
    public void SetupBaseline() => Open(ProfileStore.Baseline);

    [GlobalSetup(Target = nameof(MemoryRandomAccess))]
    public void SetupMemoryRandomAccess() => Open(ProfileStore.MemoryRandomAccess);

    [GlobalSetup(Target = nameof(BalancedMapped))]
    public void SetupBalancedMapped() => Open(ProfileStore.BalancedMapped);

    [GlobalSetup(Target = nameof(BalancedMappedHint))]
    public void SetupBalancedMappedHint() => Open(ProfileStore.BalancedMappedHint);

    [GlobalSetup(Target = nameof(SpeedMappedPrefetch))]
    public void SetupSpeedMappedPrefetch() => Open(ProfileStore.SpeedMappedPrefetch);

    [GlobalSetup(Target = nameof(SpeedManagedArray))]
    public void SetupSpeedManagedArray() => Open(ProfileStore.SpeedManagedArray);

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        CloseData();
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Lookups)]
    public int Baseline() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int MemoryRandomAccess() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int BalancedMapped() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int BalancedMappedHint() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int SpeedMappedPrefetch() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int SpeedManagedArray() => Run();

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(0, 0, DataSet.SizeOf(data.BinaryPath));

    private void Open(ProfileStore store)
    {
        OpenData();
        _queries = QuerySet.Load(Data.QueriesPath);
        _store?.Dispose();
        _store = Profiles.Open(store, Data);
        Verifier.CheckStore(_store, _queries, store.ToString());
    }

    private int Run()
    {
        var store = _store!;
        var queries = _queries!;
        var found = 0;
        if (Query == LookupQuery.Candidates24)
        {
            for (var i = 0; i < Lookups; i++)
            {
                if (store.FindFirst(queries.Candidates(_next++ % queries.CandidateGroups), out _) >= 0)
                    found++;
            }

            return found;
        }

        var hashes = Query == LookupQuery.ActiveHit ? queries.ActiveHits : queries.Misses;
        for (var i = 0; i < Lookups; i++)
        {
            if (store.Find(hashes[_next++ % hashes.Length]) != WhiteListFlatFileList.None)
                found++;
        }

        return found;
    }
}

/// <summary>
/// #464, step 10: each profile's refresh, 7z → binary day file (<see cref="RefreshProfile"/>), one per iteration, checked against
/// <c>day.bin</c>. The <c>profiles</c> scenario adds each one's peak working set and private bytes, each in a process of its own.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ProfileRefreshAlternatives : ArchiveBenchmark
{
    [Benchmark(Baseline = true)]
    public Task Balanced() => RunTask(Profiles.RefreshAsync(RefreshProfile.Balanced, Data, Output, Work));

    [Benchmark]
    public Task Memory() => RunTask(Profiles.RefreshAsync(RefreshProfile.Memory, Data, Output, Work));

    [Benchmark]
    public Task Speed() => RunTask(Profiles.RefreshAsync(RefreshProfile.Speed, Data, Output, Work));

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), data.Hashes, Math.Max(0, DataSet.SizeOf(data.ArchivePath)));
}
