using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Alternatives.MaskCandidates;
using OpenUrzednik.Benchmarks.Alternatives.Profiles;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks.Alternatives.Checks;

/// <summary>A profile's whole check (#464): the chains of an account's mask candidates, then their lookups.</summary>
public enum CheckProfile
{
    /// <summary>Today: the baseline chain (<c>SHA512.HashData</c> + hex), one by one, and ADR-0027's store.</summary>
    Baseline,

    /// <summary>One thread: the best single-thread chains here (AVX-512 or AVX2 multi-buffer, else fused scalar), <c>RandomAccess</c> reads.</summary>
    Memory,

    /// <summary>The Memory profile's chains and the mapped day file.</summary>
    Balanced,

    /// <summary>Multi-buffer chains across cores (AVX2, else fused scalar on <c>Parallel.For</c>) and the mapped day file.</summary>
    Speed,
}

/// <summary>The chains and the store of each <see cref="CheckProfile"/>, on this runtime and hardware.</summary>
internal static class CheckProfiles
{
    internal static readonly CheckProfile[] All = Compat.EnumValues<CheckProfile>();

    /// <summary>The chain strategy (a name without spaces, for the child's STATS line, and the function).</summary>
    internal static (string Name, Action<byte[], int, byte[]> Chains) Chains(CheckProfile profile)
    {
        switch (profile)
        {
            case CheckProfile.Baseline:
                return ("baseline-sequential", static (m, c, d) => CandidateChains.Sequential(HashChains.Baseline, m, c, d));
            case CheckProfile.Speed:
                return RunsOnAttribute.CanRunHere(Runs.Net | Runs.Vector256)
                    ? ("multi-buffer-x4-parallel", static (m, c, d) => CandidateChains.MultiBufferParallel(LaneWidth.V256, m, c, d))
                    : ("fused-scalar-parallel", static (m, c, d) => CandidateChains.Parallel(Sha512Fused.Chain, m, c, d));
            default:
                if (RunsOnAttribute.CanRunHere(Runs.Net | Runs.Vector512))
                    return ("multi-buffer-x8", static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V512, m, c, d));
                if (RunsOnAttribute.CanRunHere(Runs.Net | Runs.Vector256))
                    return ("multi-buffer-x4", static (m, c, d) => CandidateChains.MultiBuffer(LaneWidth.V256, m, c, d));
                return ("fused-scalar-sequential", static (m, c, d) => CandidateChains.Sequential(Sha512Fused.Chain, m, c, d));
        }
    }

    internal static ProfileStore Store(CheckProfile profile) => profile switch
    {
        CheckProfile.Baseline => ProfileStore.Baseline,
        CheckProfile.Memory => ProfileStore.MemoryRandomAccess,
        _ => ProfileStore.BalancedMapped,
    };
}

/// <summary>
/// The messages of one check, rewritten in place for each new account (no allocation per check): the exact message
/// (<c>date + NIP + account</c>), then one per mask of the account's bank with the mask's <c>Y</c> digits taken from the account.
/// Every account is at the busiest bank (<see cref="ChainInputs.BusiestBank"/>), so a check has the most candidates the day has.
/// </summary>
internal sealed class CheckInputs
{
    internal const string Date = "20261214";

    private const int AccountOffset = 18;
    private const int AccountLength = 26;

    private readonly string _bank;
    private readonly int[][] _digits;
    private readonly byte[] _template;

    internal CheckInputs(IReadOnlyList<string> masks)
    {
        Masks = masks;
        (_bank, _) = ChainInputs.BusiestBank(masks);
        var bankMasks = masks.Where(mask => string.CompareOrdinal(mask, 2, _bank, 0, 8) == 0).ToList();
        _template = CandidateChains.Messages(Date, ChainInputs.BenchmarkNip, Account(0), bankMasks, out var count);
        Count = count;

        // Per message, the account positions taken from the account: all of them for the exact message, the Y positions for a candidate.
        _digits = new int[count][];
        _digits[0] = Enumerable.Range(0, AccountLength).ToArray();
        for (var i = 1; i < count; i++)
            _digits[i] = Enumerable.Range(0, AccountLength).Where(j => bankMasks[i - 1][j] == 'Y').ToArray();
    }

    internal IReadOnlyList<string> Masks { get; }

    /// <summary>The messages of a check: the exact one and the candidates (24 on the real day and the synthetic one's made-up masks).</summary>
    internal int Count { get; }

    internal byte[] NewBuffer() => (byte[])_template.Clone();

    /// <summary>The made-up account of check <paramref name="sequence"/>: <c>61</c>, the bank, then the sequence as 16 digits.</summary>
    internal string Account(long sequence) => "61" + _bank + sequence.ToString("D16", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Writes check <paramref name="sequence"/>'s messages into <paramref name="messages"/> (from <see cref="NewBuffer"/>).</summary>
    internal void Fill(long sequence, byte[] messages)
    {
        Span<byte> account = stackalloc byte[AccountLength];
        account[0] = (byte)'6';
        account[1] = (byte)'1';
        for (var i = 0; i < 8; i++)
            account[2 + i] = (byte)_bank[i];
        var rest = sequence;
        for (var i = AccountLength - 1; i >= 10; i--)
        {
            account[i] = (byte)('0' + (rest % 10));
            rest /= 10;
        }

        for (var message = 0; message < _digits.Length; message++)
        {
            var offset = (message * ChainInputs.MessageLength) + AccountOffset;
            foreach (var position in _digits[message])
                messages[offset + position] = account[position];
        }
    }

    /// <summary>Fails unless <see cref="Fill"/> writes what <see cref="CandidateChains.Messages"/> builds, for a few accounts.</summary>
    internal void Check()
    {
        var buffer = NewBuffer();
        foreach (var sequence in new[] { 0L, 7L, 123_456_789L, 9_999_999_999_999_999L })
        {
            Fill(sequence, buffer);
            var expected = CandidateChains.Messages(Date, ChainInputs.BenchmarkNip, Account(sequence), Masks, out var count);
            Verifier.Expect(count == Count && buffer.AsSpan().SequenceEqual(expected), "the check's messages differ from CandidateChains.Messages");
        }
    }
}
