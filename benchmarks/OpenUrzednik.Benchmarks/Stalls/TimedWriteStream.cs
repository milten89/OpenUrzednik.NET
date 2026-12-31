using System.Diagnostics.CodeAnalysis;

#if !NET
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>
/// Wraps a file <c>BinaryDayWriter</c> writes (the JSON decoder's <c>DecoderSettings.WrapFile</c>, #548): it passes every call on and
/// reports the end of each write and the close to a <see cref="WriteTimeline"/>. The writer flushes the file to the disk on the file
/// stream itself, past the wrapper, so the flush shows as the time between the last write and the close.
/// </summary>
internal sealed class TimedWriteStream : Stream
{
    private readonly Stream _inner;
    private readonly WriteTimeline _timeline;

    internal TimedWriteStream(Stream inner, WriteTimeline timeline)
    {
        _inner = inner;
        _timeline = timeline;
    }

    public override bool CanRead => _inner.CanRead;

    public override bool CanSeek => _inner.CanSeek;

    public override bool CanWrite => _inner.CanWrite;

    public override long Length => _inner.Length;

    public override long Position { get => _inner.Position; set => _inner.Position = value; }

    public override void Flush() => _inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => _inner.ReadAsync(buffer, offset, count, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

    public override void SetLength(long value) => _inner.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count)
    {
        _inner.Write(buffer, offset, count);
        _timeline.Wrote();
    }

    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        await _inner.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);
        _timeline.Wrote();
    }

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => _inner.ReadAsync(buffer, cancellationToken);

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _inner.Write(buffer);
        _timeline.Wrote();
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await _inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
        _timeline.Wrote();
    }
#endif

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the file stream passed to its constructor: BinaryDayWriter disposes only the wrapper.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timeline.CloseStarted();
            _inner.Dispose();
            _timeline.CloseEnded();
        }

        base.Dispose(disposing);
    }
}
