#if NET
using System.Security.Cryptography;
#endif

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The hash chain of the flat file (ADR-0027): <c>liczbaTransformacji</c> rounds of <c>s = lowercase_hex(SHA-512(UTF-8(s)))</c> from the
/// first message (<see cref="ChainInput"/>); the lists hold the last round's hex, so the result is the last digest's 64 bytes.
/// </summary>
/// <remarks>
/// <see cref="ComputeAllParallel(byte[], int, int, WhiteListFlatFileHash[], int, CancellationToken)"/> is the one entry point of a
/// lookup's candidates: on one thread by default, over the cores with the Speed profile (#479), and on .NET each thread runs several
/// chains at once in vector lanes (<c>MultiBufferSha512</c>, #478). For one chain, each target runs the fastest chain #464 measured
/// (#477), with no allocation per chain: on .NET one <c>IncrementalHash</c> per thread, reused for every round of every chain, and the BCL's hex into a stack
/// buffer; on netstandard2.0 the managed <see cref="FusedSha512"/>, which never leaves the 128-byte block.
/// </remarks>
internal static class HashChain
{
#if NET
    // The thread's SHA-512, reset by every GetHashAndReset: the chain runs synchronously, so a thread's chains never overlap.
    [ThreadStatic]
    private static IncrementalHash? Sha;
#endif

    /// <summary>Computes one chain of <paramref name="rounds"/> rounds (at least 1) from <paramref name="message"/>.</summary>
    internal static WhiteListFlatFileHash Compute(ReadOnlySpan<byte> message, int rounds)
    {
        Span<byte> digest = stackalloc byte[WhiteListFlatFileHash.Size];
#if NET
        Span<byte> hex = stackalloc byte[WhiteListFlatFileHash.HexLength];
        var sha = Sha ??= IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var completed = false;
        try
        {
            sha.AppendData(message);
            sha.GetHashAndReset(digest);
            for (var round = 1; round < rounds; round++)
            {
                Convert.TryToHexStringLower(digest, hex, out _);
                sha.AppendData(hex);
                sha.GetHashAndReset(digest);
            }

            completed = true;
        }
        finally
        {
            // A chain that threw may have left input in the hash: the thread's next chain starts with a new one.
            if (!completed)
            {
                // Stryker disable once Statement : equivalent, disposing only frees the dropped hash's native handle before its finalizer does
                Sha?.Dispose();
                Sha = null;
            }
        }
#else
        FusedSha512.Compute(message, rounds, digest);
#endif
        return WhiteListFlatFileHash.FromBytes(digest);
    }

    /// <summary>
    /// The fewest chains one thread of <see cref="ComputeAllParallel(byte[], int, int, WhiteListFlatFileHash[], int, CancellationToken)"/>
    /// takes: on .NET with hardware vectors one <c>Vector256</c> pass (#464 measured four lanes per thread faster than eight across
    /// the cores: 3.60 ms against 4.92 ms for 24 chains), else one chain (#464: the fused chain on .NET Framework, 7.65 ms against
    /// 52.45 ms on one thread).
    /// </summary>
#if NET
    internal static int ParallelChunk => ParallelChunkFor(MultiBufferSha512.Widest);

    /// <summary>The fewest chains per thread with at most <paramref name="widest"/> lanes per pass (<c>MultiBufferSha512.Widest</c>).</summary>
    internal static int ParallelChunkFor(int widest) => Math.Min(widest, MultiBufferSha512.Lanes256);
#else
    internal static int ParallelChunk => 1;
#endif

    /// <summary>
    /// Computes the chain of each message as <see cref="ComputeAll"/> does, spread over at most <paramref name="parallelism"/> threads
    /// (the Speed profile, ADR-0027): the messages are split into one contiguous run per thread, about <see cref="ParallelChunk"/>
    /// chains or more each (<see cref="Workers"/>), and each thread computes its run as one thread does, so the hashes are the same as
    /// on one thread.
    /// </summary>
    /// <param name="messages">The messages, one after another.</param>
    /// <param name="messageLength">The bytes of each message.</param>
    /// <param name="rounds">The rounds of each chain (at least 1).</param>
    /// <param name="hashes">One hash per message, in their order.</param>
    /// <param name="parallelism">The most threads (at least 1); with one thread, or too few chains for two, the calling thread computes
    /// them all and <paramref name="cancellationToken"/> isn't checked.</param>
    /// <param name="cancellationToken">Stops the threads from taking runs that haven't started; a run that started finishes.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the threads finished.</exception>
    internal static void ComputeAllParallel(byte[] messages, int messageLength, int rounds, WhiteListFlatFileHash[] hashes, int parallelism,
        CancellationToken cancellationToken)
        => ComputeAllParallel(messages, messageLength, rounds, hashes, parallelism, ParallelChunk, cancellationToken);

    /// <summary>
    /// As <see cref="ComputeAllParallel(byte[], int, int, WhiteListFlatFileHash[], int, CancellationToken)"/>, with at least
    /// <paramref name="minChunk"/> chains per thread (<see cref="ParallelChunk"/> in the package, any size in the tests).
    /// </summary>
    internal static void ComputeAllParallel(byte[] messages, int messageLength, int rounds, WhiteListFlatFileHash[] hashes, int parallelism,
        int minChunk, CancellationToken cancellationToken)
    {
        var workers = Workers(hashes.Length, parallelism, minChunk);
        if (workers < 2)
        {
            ComputeAll(messages, messageLength, rounds, hashes);
            return;
        }

        ComputeRuns(messages, messageLength, rounds, hashes, workers, cancellationToken);
    }

    // The runs of `workers` (at least 2) threads. A method of its own, so the one-thread path above allocates no closure: the compiler
    // creates a lambda's closure at the entry of the method that declares it. The default scheduler, not the caller's: a scheduler of
    // the app's own could run the runs one after another. The closure and the loop's state are a few allocations per check on this
    // path only, against milliseconds of chains (#464: 3 KB for 24 chains).
    private static void ComputeRuns(byte[] messages, int messageLength, int rounds, WhiteListFlatFileHash[] hashes, int workers,
        CancellationToken cancellationToken)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = cancellationToken, TaskScheduler = TaskScheduler.Default };
        Parallel.For(0, workers, options, worker =>
        {
            var first = RunStart(hashes.Length, workers, worker);
            var count = RunStart(hashes.Length, workers, worker + 1) - first;
            ComputeAll(messages.AsSpan(first * messageLength, count * messageLength), messageLength, rounds, hashes.AsSpan(first, count));
        });
    }

    /// <summary>
    /// The threads for <paramref name="count"/> chains: at most <paramref name="parallelism"/>, and at most the runs of
    /// <paramref name="minChunk"/> chains the count needs (rounded up, so 5 chains with a <paramref name="minChunk"/> of 4 take two
    /// threads of one pass each, not one thread's wider or second pass); 0 for no chains.
    /// </summary>
    internal static int Workers(int count, int parallelism, int minChunk) => Math.Min(parallelism, (count + minChunk - 1) / minChunk);

    /// <summary>
    /// The first chain of run <paramref name="worker"/> of <paramref name="workers"/> over <paramref name="count"/> chains (run
    /// <paramref name="workers"/> starts at <paramref name="count"/>): an even split, the runs' lengths differ by at most one. A day has at
    /// most 10,000 masks, so the product stays within <see cref="int"/>.
    /// </summary>
    internal static int RunStart(int count, int workers, int worker) => count * worker / workers;

    /// <summary>
    /// Computes the chain of each message: <paramref name="messages"/> holds them one after another, <paramref name="messageLength"/>
    /// bytes each, and <paramref name="hashes"/> gets one hash per message, in their order.
    /// </summary>
    /// <remarks>
    /// On .NET several chains run at once where the CPU has hardware vectors (<c>MultiBufferSha512</c>, #478: eight with
    /// AVX-512, four with AVX2), each other one through <see cref="Compute"/>; on netstandard2.0 each through <see cref="Compute"/>.
    /// </remarks>
    internal static void ComputeAll(ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes)
    {
#if NET
        MultiBufferSha512.ComputeAll(messages, messageLength, rounds, hashes, MultiBufferSha512.Widest);
#else
        for (var i = 0; i < hashes.Length; i++)
            hashes[i] = Compute(messages.Slice(i * messageLength, messageLength), rounds);
#endif
    }
}
