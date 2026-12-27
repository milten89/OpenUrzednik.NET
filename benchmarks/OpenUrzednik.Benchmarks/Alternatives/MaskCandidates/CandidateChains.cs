using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.MF.WhiteList.FlatFile;

using PackageChain = OpenUrzednik.MF.WhiteList.FlatFile.Checks.HashChain;

namespace OpenUrzednik.Benchmarks.Alternatives.MaskCandidates;

/// <summary>
/// The chains of one virtual-account check side by side (#464, step 2): the exact hash and up to 23 mask candidates, every message
/// <see cref="ChainInputs.MessageLength"/> bytes, digest <c>i</c> at <c>digests[i * 64]</c>. One by one with any chain function, in
/// parallel across cores, several per vector (<see cref="Sha512Fused"/>), or both.
/// </summary>
internal static class CandidateChains
{
    /// <summary>One chain after another.</summary>
    internal static void Sequential(ChainFunction chain, byte[] messages, int count, byte[] digests)
    {
        for (var i = 0; i < count; i++)
            chain(Message(messages, i), ChainInputs.Rounds, digests.AsSpan(i * 64, 64));
    }

    /// <summary>One chain per work item of <see cref="Parallel.For(int, int, Action{int})"/>, on the thread pool.</summary>
    internal static void Parallel(ChainFunction chain, byte[] messages, int count, byte[] digests)
        => System.Threading.Tasks.Parallel.For(0, count, i => chain(Message(messages, i), ChainInputs.Rounds, digests.AsSpan(i * 64, 64)));

    /// <summary><paramref name="width"/> chains per pass of the managed SHA-512 on one thread.</summary>
    internal static void MultiBuffer(LaneWidth width, byte[] messages, int count, byte[] digests)
        => Sha512Fused.Chains(width, messages, ChainInputs.MessageLength, count, ChainInputs.Rounds, digests);

    /// <summary>One group of <paramref name="width"/> chains per work item on the thread pool.</summary>
    internal static void MultiBufferParallel(LaneWidth width, byte[] messages, int count, byte[] digests)
    {
        var lanes = (int)width;
        var groups = (count + lanes - 1) / lanes;
        System.Threading.Tasks.Parallel.For(0, groups, group =>
        {
            var first = group * lanes;
            var used = Math.Min(lanes, count - first);
            Sha512Fused.Chains(width, messages.AsSpan(first * ChainInputs.MessageLength, used * ChainInputs.MessageLength),
                ChainInputs.MessageLength, used, ChainInputs.Rounds, digests.AsSpan(first * 64, used * 64));
        });
    }

    /// <summary>
    /// The verifier's order without vectors in the first step: the exact hash alone (scalar managed SHA-512), then the candidates
    /// <paramref name="width"/> at a time, as a miss at a bank with masks costs it.
    /// </summary>
    internal static void ExactThenCandidates(LaneWidth width, byte[] messages, int count, byte[] digests)
    {
        Sha512Fused.Chain(Message(messages, 0), ChainInputs.Rounds, digests.AsSpan(0, 64));
        Sha512Fused.Chains(width, messages.AsSpan(ChainInputs.MessageLength), ChainInputs.MessageLength, count - 1, ChainInputs.Rounds,
            digests.AsSpan(64));
    }

    /// <summary>
    /// The package's code in the verifier's order (#478): the exact hash alone (<c>HashChain.Compute</c>), then the candidates through
    /// <c>HashChain.ComputeAll</c>, which runs them in Vector512 or Vector256 lanes on .NET where the CPU has them, and one by one on
    /// .NET Framework. The hash array is the one the verifier allocates per check.
    /// </summary>
    internal static void Package(byte[] messages, int count, byte[] digests)
    {
        PackageChain.Compute(Message(messages, 0), ChainInputs.Rounds).CopyTo(digests.AsSpan(0, 64));
        var hashes = new WhiteListFlatFileHash[count - 1];
        PackageChain.ComputeAll(messages.AsSpan(ChainInputs.MessageLength), ChainInputs.MessageLength, ChainInputs.Rounds, hashes);
        for (var i = 0; i < hashes.Length; i++)
            hashes[i].CopyTo(digests.AsSpan((i + 1) * 64, 64));
    }

    /// <summary>
    /// The package's code in the verifier's order with the Speed profile (#479): the exact hash alone, then the candidates through
    /// <c>HashChain.ComputeAllParallel</c> over every logical processor. The candidates' messages and hashes are arrays the verifier
    /// allocates per check, so this copies them out.
    /// </summary>
    internal static void PackageParallel(byte[] messages, int count, byte[] digests)
    {
        PackageChain.Compute(Message(messages, 0), ChainInputs.Rounds).CopyTo(digests.AsSpan(0, 64));
        var candidates = messages.AsSpan(ChainInputs.MessageLength, (count - 1) * ChainInputs.MessageLength).ToArray();
        var hashes = new WhiteListFlatFileHash[count - 1];
        PackageChain.ComputeAllParallel(candidates, ChainInputs.MessageLength, ChainInputs.Rounds, hashes, Environment.ProcessorCount, CancellationToken.None);
        for (var i = 0; i < hashes.Length; i++)
            hashes[i].CopyTo(digests.AsSpan((i + 1) * 64, 64));
    }

    /// <summary>The messages of <paramref name="account"/>'s check: the exact one, then one per candidate of its bank's masks.</summary>
    internal static byte[] Messages(string date, string nip, string account, IEnumerable<string> masks, out int count)
    {
        var accounts = new List<string> { account };
        accounts.AddRange(ChainInputs.MaskCandidates(account, masks));
        count = accounts.Count;
        var messages = new byte[count * ChainInputs.MessageLength];
        for (var i = 0; i < count; i++)
            ChainInputs.Message(date, nip, accounts[i]).CopyTo(messages, i * ChainInputs.MessageLength);
        return messages;
    }

    private static ReadOnlySpan<byte> Message(byte[] messages, int index)
        => messages.AsSpan(index * ChainInputs.MessageLength, ChainInputs.MessageLength);
}
