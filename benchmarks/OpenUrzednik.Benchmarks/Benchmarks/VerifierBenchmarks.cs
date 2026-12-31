using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// The library's <see cref="WhiteListFlatFileVerifier"/> (#322) on the data set's day in each built-in store: a whole check of a NIP and
/// an account that isn't in the file at a bank without masks (one chain, one lookup), the same at the bank with the most masks (one
/// chain, then one chain per mask candidate and a second lookup), and a NIP alone. The chain dominates: 5,000 rounds of SHA-512.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class VerifierBenchmarks : DataBenchmark
{
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [GlobalCleanup] disposes it.")]
    private LibraryStore? _store;
    private WhiteListFlatFileVerifier? _verifier;
    private string _busiestBankAccount = ChainInputs.BenchmarkAccount;

    [Params(StoreKind.LibraryDisk, StoreKind.LibraryDiskRandomAccess, StoreKind.LibraryMemory)]
    public StoreKind Store { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _store?.Dispose();
        _store = LibraryStore.Load(Store, Data);
        _verifier = new WhiteListFlatFileVerifier(_store.Store);
        var masks = _store.Store.GetDayAsync(_store.Day).GetAwaiter().GetResult().EnsureSuccess().Masks;
        _busiestBankAccount = AccountAt(masks.Count == 0 ? "10901014" : ChainInputs.BusiestBank(masks).Bank);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _store?.Dispose();
        CloseData();
    }

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckNipBankAccountNoMasks()
        => _verifier!.CheckNipBankAccountAsync(ChainInputs.BenchmarkNip, AccountAt("99999999"), _store!.Day).GetAwaiter().GetResult().EnsureSuccess();

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckNipBankAccountBusiestBank()
        => _verifier!.CheckNipBankAccountAsync(ChainInputs.BenchmarkNip, _busiestBankAccount, _store!.Day).GetAwaiter().GetResult().EnsureSuccess();

    [Benchmark]
    public WhiteListFlatFileCheckResult CheckNip()
        => _verifier!.CheckNipAsync(ChainInputs.BenchmarkNip, _store!.Day).GetAwaiter().GetResult().EnsureSuccess();

    // A made-up account at the given bank with valid check digits (ISO 13616: 98 minus the remainder of BBAN + "PL00" by 97); also the
    // comparison's miss at the bank with the most masks (#465).
    internal static string AccountAt(string bank)
    {
        var bban = bank + "0000071219812874";
        var remainder = 0;
        foreach (var c in bban + "252100")
            remainder = ((remainder * 10) + (c - '0')) % 97;
        return (98 - remainder).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + bban;
    }
}
