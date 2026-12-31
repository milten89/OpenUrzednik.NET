using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// The package's side of the library comparison (#465): whole checks by <see cref="WhiteListFlatFileVerifier"/> on the disk store, per
/// profile (<see cref="Profile"/>, <see cref="PackageSide"/>), on the checks <c>pairs</c> picked from the data set's day
/// (<see cref="ComparisonSet"/>). Each check passes the NIP and the account as strings, so it includes their validation, as the other
/// side's includes its parsing. <c>OpenUrzednik.Benchmarks.ThirdParty</c> has a class of the same name and methods, so <c>compare.py</c>
/// pairs the two runs case by case (<c>--base-params Profile=…</c> picks a profile).
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class CheckComparisonBenchmarks : DataBenchmark
{
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private LibraryStore? _store;
    private WhiteListFlatFileVerifier? _verifier;
    private ComparisonSet? _set;
    private ComparisonCase[] _batch = [];

    [ParamsSource(nameof(Profiles))]
    public WhiteListFlatFileProfile Profile { get; set; }

    public static IEnumerable<WhiteListFlatFileProfile> Profiles => PackageSide.Profiles;

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _set = ComparisonSet.Read(Data);
        _store?.Dispose();
        _store = LibraryStore.Load(PackageSide.StoreKindOf(Profile), Data);
        _verifier = PackageSide.Verifier(_store.Store, Profile);
        foreach (var check in _set.Cases)
            ComparisonSet.Expect(check, PackageSide.Answer(Check(check)), "The package");
        _batch = _set.Batch();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        _store = null;
        CloseData();
    }

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckListed() => Check(_set!.Listed);

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckMissAtMaskedBank() => Check(_set!.MissAtMaskedBank);

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckVirtualHit() => Check(_set!.VirtualHit);

    /// <summary>
    /// <see cref="ComparisonSet.BatchSize"/> checks spread over the cores with <c>Parallel.For</c>, as the other library's
    /// <c>CheckManyAsync</c> spreads its batch; the package has no batch method, so this is what an app would write.
    /// </summary>
    [Benchmark(OperationsPerInvoke = ComparisonSet.BatchSize)]
    public WhiteListFlatFileCheckResult[] CheckMany()
    {
        var results = new WhiteListFlatFileCheckResult[_batch.Length];
        Parallel.For(0, _batch.Length, i => results[i] = Check(_batch[i]));
        return results;
    }

    private WhiteListFlatFileCheckResult Check(ComparisonCase check) => PackageSide.Check(_verifier!, check, _store!.Day);
}
