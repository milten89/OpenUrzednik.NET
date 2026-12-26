using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Alternatives.Lookup;

/// <summary>What one operation of <see cref="LookupAlternatives"/> looks up.</summary>
public enum LookupQuery
{
    /// <summary>An exact hash of the active list (one list searched).</summary>
    ActiveHit,

    /// <summary>An exact hash of the exempt list (both lists searched).</summary>
    ExemptHit,

    /// <summary>A hash in neither list (both lists searched).</summary>
    Miss,

    /// <summary>24 candidates, all misses, one by one (a virtual account's worst case).</summary>
    Candidates24,
}

/// <summary>
/// #464, step 3: one warm lookup per search method (<see cref="LookupMethod"/>), cycling through the data set's 65,536 known hashes of
/// each kind as <see cref="LookupBenchmarks"/> does. <c>Baseline</c> is ADR-0027's disk store (the 64K index and a binary search with
/// <c>SequenceCompareTo</c>). Each method's global setup opens only its own structure and checks it with <c>verify</c>'s store check;
/// <c>Size MB</c> is the day file plus what the method adds (an index in memory, the Eytzinger image).
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class LookupAlternatives : DataBenchmark
{
    private const int Lookups = 256;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private IHashStore? _store;
    private QuerySet? _queries;
    private int _next;

    [Params(LookupQuery.ActiveHit, LookupQuery.ExemptHit, LookupQuery.Miss, LookupQuery.Candidates24)]
    public LookupQuery Query { get; set; }

    [GlobalSetup(Target = nameof(Baseline))]
    public void SetupBaseline() => Open(LookupMethod.Baseline);

    [GlobalSetup(Target = nameof(PreCompare8))]
    public void SetupPreCompare8() => Open(LookupMethod.PreCompare8);

    [GlobalSetup(Target = nameof(Branchless))]
    public void SetupBranchless() => Open(LookupMethod.Branchless);

    [GlobalSetup(Target = nameof(InterpolationInBucket))]
    public void SetupInterpolationInBucket() => Open(LookupMethod.InterpolationInBucket);

    [GlobalSetup(Target = nameof(LibraryInterpolation))]
    public void SetupLibraryInterpolation() => Open(LookupMethod.LibraryInterpolation);

    [GlobalSetup(Target = nameof(InterpolationWholeList))]
    public void SetupInterpolationWholeList() => Open(LookupMethod.InterpolationWholeList);

    [GlobalSetup(Target = nameof(IndexInMemory))]
    public void SetupIndexInMemory() => Open(LookupMethod.IndexInMemory);

    [GlobalSetup(Target = nameof(Index20))]
    public void SetupIndex20() => Open(LookupMethod.Index20);

    [GlobalSetup(Target = nameof(Index24))]
    public void SetupIndex24() => Open(LookupMethod.Index24);

    [GlobalSetup(Target = nameof(Eytzinger))]
    public void SetupEytzinger() => Open(LookupMethod.Eytzinger);

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        CloseData();
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = Lookups)]
    public int Baseline() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int PreCompare8() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Branchless() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int InterpolationInBucket() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int LibraryInterpolation() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int InterpolationWholeList() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int IndexInMemory() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Index20() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Index24() => Run();

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int Eytzinger() => Run();

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var method = Enum.Parse<LookupMethod>(MethodName(benchmarkCase));
        return new BenchmarkVolume(0, 0, DataSet.SizeOf(data.BinaryPath) + LookupStores.ExtraBytes(method, data));
    }

    private void Open(LookupMethod method)
    {
        OpenData();
        _queries = QuerySet.Load(Data.QueriesPath);
        _store?.Dispose();
        _store = LookupStores.Open(method, Data);
        Verifier.CheckStore(_store, _queries, method.ToString());
    }

    // Lookups operations per invocation: single lookups, or groups of 24 candidates (so Candidates24 reports the time per group).
    private int Run()
    {
        var store = _store!;
        var queries = _queries!;
        if (Query == LookupQuery.Candidates24)
        {
            var found = 0;
            for (var i = 0; i < Lookups; i++)
            {
                var group = _next++ % queries.CandidateGroups;
                if (store.FindFirst(queries.Candidates(group), out _) >= 0)
                    found++;
            }

            return found;
        }

        var hashes = Query switch
        {
            LookupQuery.ActiveHit => queries.ActiveHits,
            LookupQuery.ExemptHit => queries.ExemptHits,
            _ => queries.Misses,
        };
        var hits = 0;
        var next = _next % hashes.Length;
        for (var i = 0; i < Lookups; i++)
        {
            if (store.Find(hashes[next]) != WhiteListFlatFileList.None)
                hits++;
            if (++next == hashes.Length)
                next = 0;
        }

        _next = next;
        return hits;
    }
}
