using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// Question 1 (and SQLite's lookup, question 2): one lookup in each prototype store, warm cache. The exact hash of an active taxpayer
/// (one list searched), of an exempt one (both lists), a miss (both lists), and the worst case of a virtual account: 24 candidates,
/// all misses, asked one by one and in one batch. The library's own stores (#322) run the same cases through their public
/// <c>FindAsync</c>. Each invocation cycles through the data set's known hashes, so the time is per
/// lookup (or per group of 24) over many buckets. The cold cache is the <c>cold</c> scenario's.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class LookupBenchmarks : DataBenchmark
{
    private const int Lookups = 256;
    private const int Groups = 16;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private IHashStore? _store;
    private QuerySet? _queries;
    private int _next;

    [Params(StoreKind.RandomAccess, StoreKind.MemoryMapped, StoreKind.ManagedArray, StoreKind.Sqlite, StoreKind.LibraryDisk, StoreKind.LibraryDiskRandomAccess, StoreKind.LibraryMemory)]
    public StoreKind Store { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _queries = QuerySet.Load(Data.QueriesPath);
        _store?.Dispose();
        _store = HashStores.Open(Store, Data);
        Verifier.CheckStore(_store, _queries, Store.ToString());
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        CloseData();
    }

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int ExactHitActive() => Run(_queries!.ActiveHits);

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int ExactHitExempt() => Run(_queries!.ExemptHits);

    [Benchmark(OperationsPerInvoke = Lookups)]
    public int ExactMiss() => Run(_queries!.Misses);

    [Benchmark(OperationsPerInvoke = Groups)]
    public int Candidates24OneByOne()
    {
        var store = _store!;
        var found = 0;
        for (var i = 0; i < Groups; i++)
        {
            foreach (var candidate in NextGroup())
            {
                if (store.Find(candidate) != WhiteListFlatFileList.None)
                {
                    found++;
                    break;
                }
            }
        }

        return found;
    }

    [Benchmark(OperationsPerInvoke = Groups)]
    public int Candidates24Batch()
    {
        var store = _store!;
        var found = 0;
        for (var i = 0; i < Groups; i++)
        {
            if (store.FindFirst(NextGroup(), out _) >= 0)
                found++;
        }

        return found;
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var size = Parameter<StoreKind>(benchmarkCase, nameof(Store)) switch
        {
            StoreKind.Sqlite => DataSet.SizeOf(data.SqlitePath),
            StoreKind.ManagedArray => data.ListBytes + (2L * 256 * 1024),
            StoreKind.LibraryMemory => data.ListBytes + (2L * PrefixIndex.BoundsLength * sizeof(int)),
            _ => DataSet.SizeOf(data.BinaryPath),
        };
        return new BenchmarkVolume(0, 0, size);
    }

    private int Run(WhiteListFlatFileHash[] hashes)
    {
        var store = _store!;
        var found = 0;
        var next = _next % hashes.Length;
        for (var i = 0; i < Lookups; i++)
        {
            if (store.Find(hashes[next]) != WhiteListFlatFileList.None)
                found++;
            if (++next == hashes.Length)
                next = 0;
        }

        _next = next;
        return found;
    }

    private ReadOnlySpan<WhiteListFlatFileHash> NextGroup()
    {
        var queries = _queries!;
        var group = _next % queries.CandidateGroups;
        _next++;
        return queries.Candidates(group);
    }
}
