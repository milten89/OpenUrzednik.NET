#if !NET
using System.Runtime.InteropServices;

namespace System.IO
{
    /// <summary>The memory-based stream methods .NET has and .NET Framework doesn't.</summary>
    public static class StreamPolyfills
    {
        public static ValueTask<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
                return new ValueTask<int>(stream.ReadAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken));

            throw new NotSupportedException("Tests read into arrays.");
        }

        public static ValueTask WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (MemoryMarshal.TryGetArray(buffer, out var segment))
                return new ValueTask(stream.WriteAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken));

            throw new NotSupportedException("Tests write from arrays.");
        }
    }
}

namespace System
{
    /// <summary>The one-shot SHA-256 method .NET has and .NET Framework doesn't.</summary>
    [Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
    public static class Sha256Polyfills
    {
        extension(System.Security.Cryptography.SHA256)
        {
            public static byte[] HashData(byte[] source)
            {
                using var sha = System.Security.Cryptography.SHA256.Create();
                return sha.ComputeHash(source);
            }
        }
    }

    /// <summary>The one-shot SHA-512 method .NET has and .NET Framework doesn't.</summary>
    [Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "C# 14 compiles each extension block into a nested marker type of this class; CA1034 reports that generated type, not a nested type the code declares.")]
    public static class Sha512Polyfills
    {
        extension(System.Security.Cryptography.SHA512)
        {
            public static byte[] HashData(byte[] source)
            {
                using var sha = System.Security.Cryptography.SHA512.Create();
                return sha.ComputeHash(source);
            }
        }
    }
}
#endif
