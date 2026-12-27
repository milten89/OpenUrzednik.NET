using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>
/// #464, step 1: one hash chain of 5,000 rounds (the exact hash of a check, ADR-0027) per implementation. <c>Baseline</c> is the
/// straightforward version (#322 hasn't written its own yet); the global setup checks every case against it on a made-up NIP and
/// account, and <c>verify</c> checks them all against the ministry's test pairs.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class HashChainAlternatives
{
    private readonly byte[] _message = ChainInputs.Message("20261214", ChainInputs.BenchmarkNip, ChainInputs.BenchmarkAccount);
    private readonly byte[] _digest = new byte[64];

    [GlobalSetup]
    public void Setup()
    {
        var expected = new byte[64];
        HashChains.Baseline(_message, ChainInputs.Rounds, expected);
        foreach (var (name, runs, function) in HashChains.All)
        {
            if (!RunsOnAttribute.CanRunHere(runs))
                continue;
            Array.Clear(_digest, 0, _digest.Length);
            function(_message, ChainInputs.Rounds, _digest);
            Verifier.Expect(_digest.AsSpan().SequenceEqual(expected), name + " gives another digest than the baseline");
        }
    }

    [Benchmark(Baseline = true)]
    public byte Baseline() => Run(HashChains.Baseline);

    [Benchmark]
    [RunsOn(Runs.Net)]
    public byte TryHashDataNibbleHex() => Run(HashChains.TryHashDataNibbles);

    [Benchmark]
    [RunsOn(Runs.Net)]
    public byte TryHashDataTableHex() => Run(HashChains.TryHashDataTable);

    [Benchmark]
    [RunsOn(Runs.Net)]
    public byte TryHashDataSimdHex() => Run(HashChains.TryHashDataSimd);

    [Benchmark]
    [RunsOn(Runs.Net10)]
    public byte TryHashDataBclHex() => Run(HashChains.TryHashDataBcl);

    [Benchmark]
    public byte IncrementalHashReused() => Run(HashChains.IncrementalHashReused);

    [Benchmark]
    public byte Sha512CreateReused() => Run(HashChains.Sha512CreateReused);

    [Benchmark]
    [RunsOn(Runs.NetFramework)]
    public byte Sha512ManagedReused() => Run(HashChains.Sha512ManagedReused);

    [Benchmark]
    [RunsOn(Runs.NetFramework)]
    public byte Sha512CngReused() => Run(HashChains.Sha512CngReused);

    [Benchmark]
    [RunsOn(Runs.NetFramework)]
    public byte Sha512CspReused() => Run(HashChains.Sha512CspReused);

    [Benchmark]
    public byte FusedManagedScalar() => Run(Sha512Fused.Chain);

    [Benchmark]
    public byte Package() => Run(HashChains.Package);

    private byte Run(ChainFunction function)
    {
        function(_message, ChainInputs.Rounds, _digest);
        return _digest[0];
    }
}
