#if NET
using System.Security.Cryptography;
#endif

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The hash chain of the flat file (ADR-0027): <c>liczbaTransformacji</c> rounds of <c>s = lowercase_hex(SHA-512(UTF-8(s)))</c> from the
/// first message (<see cref="ChainInput"/>); the lists hold the last round's hex, so the result is the last digest's 64 bytes.
/// </summary>
/// <remarks>
/// <see cref="ComputeAll"/> is the one entry point of a lookup's candidates: on .NET it runs several chains at once in vector lanes
/// (<c>MultiBufferSha512</c>, #478). For one chain, each target runs the fastest chain #464 measured (#477), with no allocation per
/// chain: on .NET one <c>IncrementalHash</c> per thread, reused for every round of every chain, and the BCL's hex into a stack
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
