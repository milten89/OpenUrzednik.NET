// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/src/Polyfills/StreamMemoryPolyfills.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Private.CoreLib/src/System/IO/Stream.cs
// Ported from dotnet/runtime: Stream.ReadAsync(Memory<byte>, CancellationToken) and
// Stream.WriteAsync(ReadOnlyMemory<byte>, CancellationToken) as dotnet/runtime's own downlevel copy has them
// (src/libraries/Common/src/Polyfills/StreamMemoryPolyfills.cs, the base Stream's code in src/libraries/System.Private.CoreLib/src/
// System/IO/Stream.cs), and Stream.ReadExactlyAsync(Memory<byte>, CancellationToken) with ReadAtLeastAsyncCore (Stream.cs; the
// internal ValueTask.DangerousCreateFromTypedValueTask becomes the public equivalent). tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/
// Polyfills/StreamPolyfillsTest.*.cs runs .NET's tests of these members on them.
#if !NET
using System.Buffers;
using System.Runtime.InteropServices;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// netstandard2.0 has only the array overloads of <see cref="Stream"/>'s async reads and writes: these members give it the .NET
/// signatures the package uses, so the call sites need no <c>#if</c>.
/// </summary>
internal static class StreamPolyfills
{
    internal static ValueTask<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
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

    internal static ValueTask WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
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

    /// <summary><c>Stream.ReadExactlyAsync</c> (.NET 7): reads until the buffer is full, or throws <see cref="EndOfStreamException"/>.</summary>
    internal static ValueTask ReadExactlyAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var vt = ReadAtLeastAsyncCore(stream, buffer, buffer.Length, throwOnEndOfStream: true, cancellationToken);
        return vt.IsCompletedSuccessfully ? default : new ValueTask(vt.AsTask());
    }

    private static async ValueTask<int> ReadAtLeastAsyncCore(Stream stream, Memory<byte> buffer, int minimumBytes, bool throwOnEndOfStream, CancellationToken cancellationToken)
    {
        var totalRead = 0;
        while (totalRead < minimumBytes)
        {
            var read = await stream.ReadAsync(buffer.Slice(totalRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                if (throwOnEndOfStream)
                    throw new EndOfStreamException("Unable to read beyond the end of the stream.");

                return totalRead;
            }

            totalRead += read;
        }

        return totalRead;
    }
}
#endif
