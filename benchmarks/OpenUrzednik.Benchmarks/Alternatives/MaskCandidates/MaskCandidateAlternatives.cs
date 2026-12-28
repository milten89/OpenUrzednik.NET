using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks.Alternatives.MaskCandidates;

/// <summary>
/// #464, step 2: every chain of a check of an account at the bank with the most masks in the data set (the real day: 23), so the
/// exact hash and 23 candidates, 24 chains. <c>Baseline</c> runs them one by one with the baseline chain; the others one by one with a
/// faster chain, across cores, several per vector, or both. <c>ExactThenCandidates512</c> is the verifier's order (ADR-0027: the exact
/// hash first, the candidates after a miss) with the candidates eight at a time; <c>Package</c> the same order with the package's code
/// (#478), and <c>PackageSpeed</c> with the Speed profile's candidates over the cores (#479). The global setup checks every case's 24 digests
/// against the baseline's.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class MaskCandidateAlternatives
{
    private byte[] _messages = [];
    private byte[] _digests = [];
    private int _count;

    [GlobalSetup]
    public void Setup()
    {
        var masks = Masks();
        var (bank, _) = ChainInputs.BusiestBank(masks);
        _messages = CandidateChains.Messages("20261214", ChainInputs.BenchmarkNip, ChainInputs.AccountAt(bank), masks, out _count);
        _digests = new byte[_count * 64];
        var expected = new byte[_digests.Length];
        CandidateChains.Sequential(HashChains.Baseline, _messages, _count, expected);
        foreach (var (name, runs, strategy) in Strategies)
        {
            if (!RunsOnAttribute.CanRunHere(runs))
                continue;
            Array.Clear(_digests, 0, _digests.Length);
            strategy(_messages, _count, _digests);
            Verifier.Expect(_digests.AsSpan().SequenceEqual(expected), name + " gives other digests than the baseline");
        }
    }

    [Benchmark(Baseline = true)]
    public byte Baseline() => Run(static (m, c, d) => CandidateChains.Sequential(HashChains.Baseline, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net)]
    public byte SequentialTryHashData() => Run(static (m, c, d) => CandidateChains.Sequential(HashChains.TryHashDataSimd, m, c, d));

    [Benchmark]
    public byte SequentialFusedScalar() => Run(static (m, c, d) => CandidateChains.Sequential(Sha512Fused.Chain, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net)]
    public byte ParallelTryHashData() => Run(static (m, c, d) => CandidateChains.Parallel(HashChains.TryHashDataSimd, m, c, d));

    [Benchmark]
    public byte ParallelFusedScalar() => Run(static (m, c, d) => CandidateChains.Parallel(Sha512Fused.Chain, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public byte MultiBuffer256() => Run(static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V256, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net | Runs.Vector512)]
    public byte MultiBuffer512() => Run(static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V512, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net | Runs.Vector256)]
    public byte MultiBuffer256Parallel() => Run(static (m, c, d) => CandidateChains.MultiBufferParallel(LaneWidth.V256, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net | Runs.Vector512)]
    public byte MultiBuffer512Parallel() => Run(static (m, c, d) => CandidateChains.MultiBufferParallel(LaneWidth.V512, m, c, d));

    [Benchmark]
    [RunsOn(Runs.Net | Runs.Vector512)]
    public byte ExactThenCandidates512() => Run(static (m, c, d) => CandidateChains.ExactThenCandidates(LaneWidth.V512, m, c, d));

    [Benchmark]
    public byte Package() => Run(static (m, c, d) => CandidateChains.Package(m, c, d));

    [Benchmark]
    public byte PackageSpeed() => Run(static (m, c, d) => CandidateChains.PackageParallel(m, c, d));

    /// <summary>Every strategy the class measures (and <c>verify</c> checks), with the runtimes and hardware it needs.</summary>
    internal static (string Name, Runs Runs, Action<byte[], int, byte[]> Strategy)[] Strategies =>
    [
        ("sequential, TryHashData", Runs.Net, static (m, c, d) => CandidateChains.Sequential(HashChains.TryHashDataSimd, m, c, d)),
        ("sequential, fused scalar", Runs.All, static (m, c, d) => CandidateChains.Sequential(Sha512Fused.Chain, m, c, d)),
        ("parallel, TryHashData", Runs.Net, static (m, c, d) => CandidateChains.Parallel(HashChains.TryHashDataSimd, m, c, d)),
        ("parallel, fused scalar", Runs.All, static (m, c, d) => CandidateChains.Parallel(Sha512Fused.Chain, m, c, d)),
        ("multi-buffer x2", Runs.Net, static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V128, m, c, d)),
        ("multi-buffer x4", Runs.Net | Runs.Vector256, static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V256, m, c, d)),
        ("multi-buffer x8", Runs.Net | Runs.Vector512, static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V512, m, c, d)),
        ("multi-buffer x4, parallel", Runs.Net | Runs.Vector256, static (m, c, d) => CandidateChains.MultiBufferParallel(LaneWidth.V256, m, c, d)),
        ("multi-buffer x8, parallel", Runs.Net | Runs.Vector512, static (m, c, d) => CandidateChains.MultiBufferParallel(LaneWidth.V512, m, c, d)),
        ("exact, then candidates x8", Runs.Net | Runs.Vector512, static (m, c, d) => CandidateChains.ExactThenCandidates(LaneWidth.V512, m, c, d)),
        ("package: exact, then HashChain.ComputeAll", Runs.All, static (m, c, d) => CandidateChains.Package(m, c, d)),
        ("package, Speed: exact, then HashChain.ComputeAllParallel", Runs.All, static (m, c, d) => CandidateChains.PackageParallel(m, c, d)),
    ];

    /// <summary>
    /// The data set's masks when a bank has 23 of them (the real day), else 23 made-up masks of one bank (the synthetic day's masks are
    /// spread one per bank; no data set prepared).
    /// </summary>
    internal static IReadOnlyList<string> Masks()
    {
        var data = DataSet.TryOpenCurrent();
        if (data is not null)
        {
            var masks = DayFile.Open(data.BinaryPath).Masks;
            if (ChainInputs.BusiestBank(masks).Count >= 23)
                return masks;
        }

        return Enumerable.Range(0, 23).Select(static i => MadeUpMask(10 + (i / 4), 2 + (i % 4))).ToList();
    }

    // A mask of bank 10901014 with `length` Y digits from `offset` on and X elsewhere.
    private static string MadeUpMask(int offset, int length)
    {
        var mask = ("XX10901014" + new string('X', 16)).ToCharArray();
        for (var i = offset; i < offset + length; i++)
            mask[i] = 'Y';
        return new string(mask);
    }

    private byte Run(Action<byte[], int, byte[]> strategy)
    {
        strategy(_messages, _count, _digests);
        return _digests[0];
    }
}
