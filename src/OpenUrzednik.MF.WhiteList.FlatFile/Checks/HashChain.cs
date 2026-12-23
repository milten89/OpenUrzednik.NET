using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Checks;

/// <summary>
/// The hash chain of the flat file (ADR-0027): <c>liczbaTransformacji</c> rounds of <c>s = lowercase_hex(SHA-512(UTF-8(s)))</c> from the
/// first message (<see cref="ChainInput"/>); the lists hold the last round's hex, so the result is the last digest's 64 bytes.
/// </summary>
/// <remarks>
/// <see cref="ComputeAll"/> is the one entry point of a lookup's candidates, so a faster implementation of several chains at once
/// (multi-buffer SHA-512, #478) replaces its body only. Each round hashes into a stack buffer and writes the hex digits from a table of
/// byte pairs: no allocation per round on .NET (netstandard2.0's polyfill of <c>SHA512.HashData</c> allocates the digest).
/// </remarks>
internal static class HashChain
{
    private const int HexLength = WhiteListFlatFileHash.Size * 2;

    // Each byte's two lowercase hex digits, "000102…ff": constant data in the assembly, read as one ushort per byte (the same byte order
    // in and out, so no endianness matters).
    private static ReadOnlySpan<byte> HexPairs =>
        "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f"u8 +
        "404142434445464748494a4b4c4d4e4f505152535455565758595a5b5c5d5e5f606162636465666768696a6b6c6d6e6f707172737475767778797a7b7c7d7e7f"u8 +
        "808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9fa0a1a2a3a4a5a6a7a8a9aaabacadaeafb0b1b2b3b4b5b6b7b8b9babbbcbdbebf"u8 +
        "c0c1c2c3c4c5c6c7c8c9cacbcccdcecfd0d1d2d3d4d5d6d7d8d9dadbdcdddedfe0e1e2e3e4e5e6e7e8e9eaebecedeeeff0f1f2f3f4f5f6f7f8f9fafbfcfdfeff"u8;

    /// <summary>Computes one chain of <paramref name="rounds"/> rounds (at least 1) from <paramref name="message"/>.</summary>
    internal static WhiteListFlatFileHash Compute(ReadOnlySpan<byte> message, int rounds)
    {
        Span<byte> digest = stackalloc byte[WhiteListFlatFileHash.Size];
        Span<byte> hex = stackalloc byte[HexLength];
        SHA512.HashData(message, digest);
        for (var round = 1; round < rounds; round++)
        {
            WriteHex(digest, hex);
            SHA512.HashData(hex, digest);
        }

        return WhiteListFlatFileHash.FromBytes(digest);
    }

    /// <summary>
    /// Computes the chain of each message: <paramref name="messages"/> holds them one after another, <paramref name="messageLength"/>
    /// bytes each, and <paramref name="hashes"/> gets one hash per message, in their order.
    /// </summary>
    internal static void ComputeAll(ReadOnlySpan<byte> messages, int messageLength, int rounds, Span<WhiteListFlatFileHash> hashes)
    {
        for (var i = 0; i < hashes.Length; i++)
            hashes[i] = Compute(messages.Slice(i * messageLength, messageLength), rounds);
    }

    private static void WriteHex(ReadOnlySpan<byte> digest, Span<byte> hex)
    {
        var pairs = MemoryMarshal.Cast<byte, ushort>(HexPairs);
        var destination = MemoryMarshal.Cast<byte, ushort>(hex);
        for (var i = 0; i < digest.Length; i++)
            destination[i] = pairs[digest[i]];
    }
}
