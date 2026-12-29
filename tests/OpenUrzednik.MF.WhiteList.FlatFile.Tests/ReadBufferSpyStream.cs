using System.Diagnostics.CodeAnalysis;
#if NET
using System.Runtime.InteropServices;
#endif

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Wraps a stream and adds the arrays its asynchronous reads fill that are exactly <c>bufferLength</c> long to <c>buffers</c> once each (by reference), so a test sees how many read buffers the code reading it uses. Everything else is the inner stream's.
/// </summary>
internal sealed class ReadBufferSpyStream : Stream
{
    // A constructor, not a primary one: IDisposableAnalyzers sees the stream it owns only through a field.
    private readonly Stream _inner;
    private readonly int _bufferLength;
    private readonly List<byte[]> _buffers;

    public ReadBufferSpyStream(Stream inner, int bufferLength, List<byte[]> buffers)
    {
        _buffers = buffers;
        _inner = inner;
        _bufferLength = bufferLength;
    }

    public override bool CanRead => _inner.CanRead;

    public override bool CanSeek => _inner.CanSeek;

    public override bool CanWrite => _inner.CanWrite;

    public override long Length => _inner.Length;

    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

    public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

    public override void SetLength(long value) => _inner.SetLength(value);

    public override void Flush() => _inner.Flush();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Record(buffer);
        return _inner.ReadAsync(buffer, offset, count, cancellationToken);
    }

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
            Record(segment.Array!);
        return _inner.ReadAsync(buffer, cancellationToken);
    }
#endif

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the stream passed to its constructor: the client disposes only the wrapper.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _inner.Dispose();
        base.Dispose(disposing);
    }

    private void Record(byte[] buffer)
    {
        if (buffer.Length == _bufferLength && !_buffers.Exists(known => ReferenceEquals(known, buffer)))
            _buffers.Add(buffer);
    }
}
