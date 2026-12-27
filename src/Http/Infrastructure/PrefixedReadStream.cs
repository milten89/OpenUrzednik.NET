namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// Bytes already read from a stream to recognize what it holds, followed by the rest of that stream: serves the bytes, then reads the
/// stream. The White List provider replays the start of an error body over the limit with it, the flat-file package the start of a
/// stored archive. Forward-only and read-only; disposing it leaves <paramref name="rest"/> to its owner.
/// </summary>
/// <remarks>
/// Neither .NET nor SharpCompress has such a stream: SharpCompress's <c>SharpCompressStream</c> records and rewinds, but on a
/// non-seekable stream it read 8 bytes per call after the rewind and it disposes the stream it wraps (#446).
/// </remarks>
/// <param name="prefix">The bytes already read; the first <paramref name="prefixLength"/> are served.</param>
/// <param name="prefixLength">How many bytes of <paramref name="prefix"/> were read.</param>
/// <param name="rest">The stream the bytes were read from, positioned after them.</param>
#if !NET
#pragma warning disable CA1844 // Only the Http.NetStandardBranch test host compiles this branch on net10.0: netstandard2.0's Stream has no ReadAsync(Memory<byte>, …) to override, and .NET gets the override under #if NET below.
#endif
internal sealed class PrefixedReadStream(byte[] prefix, int prefixLength, Stream rest) : Stream
#if !NET
#pragma warning restore CA1844
#endif
{
    private int _offset;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var taken = TakePrefix(buffer.AsSpan(offset, count));
        return taken > 0 ? taken : rest.Read(buffer, offset, count);
    }

    // The reads on netstandard2.0 (through HttpPolyfills' ReadAsync(Memory<byte>, …)) and CopyToAsync's on every target.
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadCoreAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => ReadCoreAsync(buffer, cancellationToken);
#endif

    // A read-only stream flushes nothing (Stream.Flush's contract for streams that don't write).
    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    // The prefix without an async state machine; the rest as the stream reads it.
    private ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var taken = TakePrefix(buffer.Span);
        return taken > 0 ? new ValueTask<int>(taken) : rest.ReadAsync(buffer, cancellationToken);
    }

    // Copies from the unread part of the prefix; 0 when it is used up (or the buffer is empty).
    private int TakePrefix(Span<byte> buffer)
    {
        var taken = Math.Min(buffer.Length, prefixLength - _offset);
        prefix.AsSpan(_offset, taken).CopyTo(buffer);
        _offset += taken;
        return taken;
    }
}
