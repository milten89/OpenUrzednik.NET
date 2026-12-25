// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/HashStatic.cs
// Ported from dotnet/runtime (src/libraries/System.Security.Cryptography/src/System/
// Security/Cryptography/HashStatic.cs: HashData's check of the destination and its exception); the hash itself is netstandard2.0's
// SHA512.ComputeHash. tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/Polyfills/Sha512PolyfillsTest.HashData.cs runs .NET's tests of
// the member on it.
#if !NET
using System.Security.Cryptography;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>SHA512.HashData(ReadOnlySpan&lt;byte&gt;, Span&lt;byte&gt;)</c> came in .NET 5: this member gives netstandard2.0 the same
/// signature, so the hash chain's call site needs no <c>#if</c>. It hashes with one <see cref="SHA512"/> per thread, through a buffer of
/// that thread (the chain runs synchronously, so a thread's calls never overlap), and copies the digest it returns.
/// </summary>
internal static class Sha512Polyfills
{
    // SHA512.HashSizeInBytes, .NET 5+.
    private const int HashSizeInBytes = 64;

    [ThreadStatic]
    private static SHA512? Sha;

    [ThreadStatic]
    private static byte[]? Buffer;

    extension(SHA512)
    {
        internal static int HashData(ReadOnlySpan<byte> source, Span<byte> destination)
        {
            if (destination.Length < HashSizeInBytes)
                throw new ArgumentException("Destination is too short.", nameof(destination));

            var sha = Sha ??= SHA512.Create();
            var buffer = Buffer;
            if (buffer is null || buffer.Length < source.Length)
                Buffer = buffer = new byte[Math.Max(source.Length, 128)];
            source.CopyTo(buffer);
            var digest = sha.ComputeHash(buffer, 0, source.Length);
            digest.CopyTo(destination);
            return digest.Length;
        }
    }
}
#endif
