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
    [ThreadStatic]
    private static SHA512? Sha;

    [ThreadStatic]
    private static byte[]? Buffer;

    extension(SHA512)
    {
        internal static int HashData(ReadOnlySpan<byte> source, Span<byte> destination)
        {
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
