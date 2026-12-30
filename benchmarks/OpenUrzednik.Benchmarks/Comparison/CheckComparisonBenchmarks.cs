using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// The package's side of the library comparison (#465): whole checks by <see cref="WhiteListFlatFileVerifier"/> with the default options
/// (the Balanced profile) on the default disk store (the day file mapped), on the checks <c>pairs</c> picked from the data set's day
/// (<see cref="ComparisonSet"/>). <c>OpenUrzednik.Benchmarks.ThirdParty</c> has a class of the same name and methods, so
/// <c>compare.py</c> pairs the two runs case by case.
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

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _set = ComparisonSet.Read(Data);
        _store?.Dispose();
        _store = LibraryStore.Load(StoreKind.LibraryDisk, Data);
        _verifier = new WhiteListFlatFileVerifier(_store.Store, options: null, timeProvider: new FixedTimeProvider(Data.Day));
        foreach (var check in _set.Cases)
            ComparisonSet.Expect(check, Answer(Check(check)), "The package");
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

    private static string Answer(WhiteListFlatFileCheckResult check)
        => ComparisonSet.Answer(check.VatStatus is not null, check.VatStatus == VatStatus.Exempt, check.VirtualAccount);

    private WhiteListFlatFileCheckResult Check(ComparisonCase check)
        => _verifier!.CheckNipBankAccountAsync(check.Nip, check.Account, _store!.Day).GetAwaiter().GetResult().EnsureSuccess();
}
