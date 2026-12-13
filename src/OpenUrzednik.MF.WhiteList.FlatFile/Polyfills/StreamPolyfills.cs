#if !NET
using System.Runtime.InteropServices;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// netstandard2.0 has only the array overloads of <see cref="Stream"/>'s async reads and writes: these members give it the .NET
/// signatures the package uses, so the call sites need no <c>#if</c>. Every buffer the package passes is backed by an array.
/// </summary>
internal static class StreamPolyfills
{
    internal static ValueTask<int> ReadAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var segment = GetArray(buffer);
        return new ValueTask<int>(stream.ReadAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken));
    }

    internal static ValueTask WriteAsync(this Stream stream, ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
    {
        var segment = GetArray(MemoryMarshal.AsMemory(buffer));
        return new ValueTask(stream.WriteAsync(segment.Array!, segment.Offset, segment.Count, cancellationToken));
    }

    /// <summary><c>Stream.ReadExactlyAsync</c> (.NET 7): reads until the buffer is full, or throws <see cref="EndOfStreamException"/>.</summary>
    internal static async ValueTask ReadExactlyAsync(this Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var segment = GetArray(buffer);
        var read = 0;
        while (read < segment.Count)
        {
            var count = await stream.ReadAsync(segment.Array!, segment.Offset + read, segment.Count - read, cancellationToken).ConfigureAwait(false);
            if (count == 0)
                throw new EndOfStreamException("Unable to read beyond the end of the stream.");
            read += count;
        }
    }

    private static ArraySegment<byte> GetArray(Memory<byte> buffer)
    {
        if (!MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
            throw new ArgumentException("The buffer must be backed by an array.", nameof(buffer));
        return segment;
    }
}
#endif
