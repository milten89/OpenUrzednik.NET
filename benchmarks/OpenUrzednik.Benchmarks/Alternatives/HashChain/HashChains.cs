using System.Security.Cryptography;
using System.Text;

using PackageChain = OpenUrzednik.MF.WhiteList.FlatFile.Checks.HashChain;

namespace OpenUrzednik.Benchmarks.Alternatives.HashChain;

/// <summary>One implementation of the hash chain: <c>rounds</c> rounds from a message, the last digest's 64 bytes.</summary>
internal delegate void ChainFunction(ReadOnlySpan<byte> message, int rounds, Span<byte> digest);

/// <summary>
/// The hash chain of ADR-0027 (<c>s = lowercase_hex(SHA-512(UTF-8(s)))</c>, <c>liczbaTransformacji</c> rounds; the list holds the last
/// digest) through the platform's SHA-512 (#464). #322 hasn't written its code yet, so <see cref="Baseline"/> is the straightforward
/// version the issue names; the others remove its allocations, change the hex encoder or the hash object. The managed SHA-512 is
/// <see cref="Sha512Fused"/>.
/// </summary>
internal static class HashChains
{
    /// <summary>Every implementation, with the runtimes it needs (<c>verify</c> checks each one this process can run).</summary>
    internal static readonly (string Name, Runs Runs, ChainFunction Function)[] All =
    [
        ("Baseline", Runs.All, Baseline),
        ("TryHashData + nibble hex", Runs.Net, TryHashDataNibbles),
        ("TryHashData + table hex", Runs.Net, TryHashDataTable),
        ("TryHashData + SIMD hex", Runs.Net, TryHashDataSimd),
        ("TryHashData + BCL UTF-8 hex", Runs.Net10, TryHashDataBcl),
        ("IncrementalHash reused", Runs.All, IncrementalHashReused),
        ("SHA512.Create() reused", Runs.All, Sha512CreateReused),
        ("SHA512Managed reused", Runs.NetFramework, Sha512ManagedReused),
        ("SHA512Cng reused", Runs.NetFramework, Sha512CngReused),
        ("SHA512CryptoServiceProvider reused", Runs.NetFramework, Sha512CspReused),
        ("Fused managed SHA-512, scalar", Runs.All, Sha512Fused.Chain),
        ("Package", Runs.All, Package),
    ];

    /// <summary>
    /// The package's chain since #477: a reused <see cref="IncrementalHash"/> on .NET, the fused managed SHA-512 on .NET Framework.
    /// Before it, #322's chain was <see cref="TryHashDataTable"/> on .NET and, on .NET Framework, a reused <c>SHA512.Create()</c>
    /// with a copy of each digest (close to <see cref="Sha512CreateReused"/>).
    /// </summary>
    internal static void Package(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
        => PackageChain.Compute(message, rounds).CopyTo(digest);

    /// <summary>
    /// The straightforward version: strings throughout. On .NET <c>SHA512.HashData</c> + <c>Convert.ToHexString</c> + lowercase, as the
    /// issue names it; on .NET Framework, which has neither, one <c>SHA512.Create()</c> per chain and <c>BitConverter.ToString</c>.
    /// </summary>
    internal static void Baseline(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
        var text = Encoding.UTF8.GetString(message.ToArray());
#pragma warning disable CA1308 // The next message is the lowercase hex of the previous digest (ADR-0027): the case is part of the data, not a normalization for comparing.
#if NET
        for (var round = 1; round < rounds; round++)
            text = Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        SHA512.HashData(Encoding.UTF8.GetBytes(text)).CopyTo(digest);
#else
        using var sha = SHA512.Create();
        for (var round = 1; round < rounds; round++)
            text = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        sha.ComputeHash(Encoding.UTF8.GetBytes(text)).CopyTo(digest);
#endif
#pragma warning restore CA1308
    }

    /// <summary><c>SHA512.TryHashData</c> into stack buffers, a digit per nibble.</summary>
    internal static void TryHashDataNibbles(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        Span<byte> hash = stackalloc byte[64];
        Span<byte> text = stackalloc byte[128];
        SHA512.TryHashData(message, hash, out _);
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Nibbles(hash, text);
            SHA512.TryHashData(text, hash, out _);
        }

        hash.CopyTo(digest);
#else
        throw NotOnFramework();
#endif
    }

    /// <summary><c>SHA512.TryHashData</c> into stack buffers, a digit pair per byte from a table.</summary>
    internal static void TryHashDataTable(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        Span<byte> hash = stackalloc byte[64];
        Span<byte> text = stackalloc byte[128];
        SHA512.TryHashData(message, hash, out _);
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Table(hash, text);
            SHA512.TryHashData(text, hash, out _);
        }

        hash.CopyTo(digest);
#else
        throw NotOnFramework();
#endif
    }

    /// <summary><c>SHA512.TryHashData</c> into stack buffers, the SIMD hex encoder.</summary>
    internal static void TryHashDataSimd(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        Span<byte> hash = stackalloc byte[64];
        Span<byte> text = stackalloc byte[128];
        SHA512.TryHashData(message, hash, out _);
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Simd(hash, text);
            SHA512.TryHashData(text, hash, out _);
        }

        hash.CopyTo(digest);
#else
        throw NotOnFramework();
#endif
    }

    /// <summary><c>SHA512.TryHashData</c> into stack buffers, .NET 10's UTF-8 <c>Convert.TryToHexStringLower</c>.</summary>
    internal static void TryHashDataBcl(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET10_0_OR_GREATER
        Span<byte> hash = stackalloc byte[64];
        Span<byte> text = stackalloc byte[128];
        SHA512.TryHashData(message, hash, out _);
        for (var round = 1; round < rounds; round++)
        {
            Convert.TryToHexStringLower(hash, text, out _);
            SHA512.TryHashData(text, hash, out _);
        }

        hash.CopyTo(digest);
#else
        throw new NotSupportedException("Convert.TryToHexStringLower over UTF-8 came in .NET 10.");
#endif
    }

    /// <summary>
    /// One <see cref="IncrementalHash"/> for the whole chain. .NET: span appends and <c>TryGetHashAndReset</c>, SIMD hex; .NET Framework:
    /// array appends and <c>GetHashAndReset</c> (a new array per round), table hex.
    /// </summary>
    internal static void IncrementalHashReused(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
#if NET
        Span<byte> hash = stackalloc byte[64];
        Span<byte> text = stackalloc byte[128];
        sha.AppendData(message);
        sha.TryGetHashAndReset(hash, out _);
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Simd(hash, text);
            sha.AppendData(text);
            sha.TryGetHashAndReset(hash, out _);
        }

        hash.CopyTo(digest);
#else
        var text = new byte[128];
        sha.AppendData(message.ToArray());
        var hash = sha.GetHashAndReset();
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Table(hash, text);
            sha.AppendData(text);
            hash = sha.GetHashAndReset();
        }

        hash.CopyTo(digest);
#endif
    }

    /// <summary>One <c>SHA512.Create()</c> for the whole chain, <c>ComputeHash</c> per round (a new array each), table hex.</summary>
    internal static void Sha512CreateReused(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
        using var sha = SHA512.Create();
        HashAlgorithmChain(sha, message, rounds, digest);
    }

    /// <summary>.NET Framework's managed SHA-512 (what <c>SHA512.Create()</c> returns there by default).</summary>
    internal static void Sha512ManagedReused(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        throw new NotSupportedException("SHA512Managed is obsolete on .NET (SYSLIB0021) and wraps the platform's SHA-512 there.");
#else
        using var sha = new SHA512Managed();
        HashAlgorithmChain(sha, message, rounds, digest);
#endif
    }

    /// <summary>.NET Framework's CNG SHA-512 (Windows' <c>bcrypt.dll</c>).</summary>
    internal static void Sha512CngReused(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        throw new NotSupportedException("The .NET Framework CNG path; .NET's SHA512 uses CNG on Windows already.");
#else
        using var sha = new SHA512Cng();
        HashAlgorithmChain(sha, message, rounds, digest);
#endif
    }

    /// <summary>.NET Framework's CAPI SHA-512 (<c>advapi32.dll</c>).</summary>
    internal static void Sha512CspReused(ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
#if NET
        throw new NotSupportedException("The .NET Framework CAPI path.");
#else
        using var sha = new SHA512CryptoServiceProvider();
        HashAlgorithmChain(sha, message, rounds, digest);
#endif
    }

    private static void HashAlgorithmChain(HashAlgorithm sha, ReadOnlySpan<byte> message, int rounds, Span<byte> digest)
    {
        var text = new byte[128];
        var hash = sha.ComputeHash(message.ToArray());
        for (var round = 1; round < rounds; round++)
        {
            HexEncoder.Table(hash, text);
            hash = sha.ComputeHash(text);
        }

        hash.CopyTo(digest);
    }

#if !NET
    private static NotSupportedException NotOnFramework() => new("SHA512.TryHashData came in .NET 5.");
#endif
}
