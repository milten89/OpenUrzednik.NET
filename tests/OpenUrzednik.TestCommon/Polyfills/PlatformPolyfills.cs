// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/Polyfills/StreamMemoryPolyfills.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/HashStatic.cs
// Ported from dotnet/runtime, for .NET Framework: Stream.ReadAsync(Memory<byte>, …) and
// Stream.WriteAsync(ReadOnlyMemory<byte>, …) as dotnet/runtime's own downlevel copy has them (src/libraries/Common/src/Polyfills/
// StreamMemoryPolyfills.cs, the base Stream's code), and SHA256.HashData(byte[]) and SHA512.HashData(byte[]) with the argument check
// of src/libraries/System.Security.Cryptography/src/System/Security/Cryptography/HashStatic.cs (the hash is .NET Framework's
// ComputeHash). tests/OpenUrzednik.Core.Tests/Polyfills runs .NET's tests of these members on them (net472) and on the BCL (.NET).
#if !NET
using System.Buffers;
using System.Runtime.InteropServices;

namespace System.IO
{
    /// <summary>The memory-based stream methods .NET has and .NET Framework doesn't.</summary>
    public static class StreamPolyfills
    {
        public static ValueTask<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (MemoryMarshal.TryGetArray<byte>(buffer, out var array))
                return new ValueTask<int>(stream.ReadAsync(array.Array!, array.Offset, array.Count, cancellationToken));

            var sharedBuffer = ArrayPool<byte>.Shared.Rent(buffer.Length);
            return FinishReadAsync(stream.ReadAsync(sharedBuffer, 0, buffer.Length, cancellationToken), sharedBuffer, buffer);

            static async ValueTask<int> FinishReadAsync(Task<int> readTask, byte[] localBuffer, Memory<byte> localDestination)
            {
                try
                {
                    var result = await readTask.ConfigureAwait(false);
                    new ReadOnlySpan<byte>(localBuffer, 0, result).CopyTo(localDestination.Span);
                    return result;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(localBuffer);
                }
            }
        }

        public static ValueTask WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (MemoryMarshal.TryGetArray(buffer, out var array))
                return new ValueTask(stream.WriteAsync(array.Array!, array.Offset, array.Count, cancellationToken));

            var sharedBuffer = ArrayPool<byte>.Shared.Rent(buffer.Length);
            buffer.Span.CopyTo(sharedBuffer);
            return new ValueTask(FinishWriteAsync(stream.WriteAsync(sharedBuffer, 0, buffer.Length, cancellationToken), sharedBuffer));

            static async Task FinishWriteAsync(Task writeTask, byte[] localBuffer)
            {
                try
                {
                    await writeTask.ConfigureAwait(false);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(localBuffer);
                }
            }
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
                ArgumentNullException.ThrowIfNull(source);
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
                ArgumentNullException.ThrowIfNull(source);
                using var sha = System.Security.Cryptography.SHA512.Create();
                return sha.ComputeHash(source);
            }
        }
    }
}
#endif
