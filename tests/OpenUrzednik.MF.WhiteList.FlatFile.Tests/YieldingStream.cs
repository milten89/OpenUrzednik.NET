using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Wraps a stream so that the async read or write its <see cref="YieldSchedule"/> names completes later on the thread pool, once the
/// schedule is released: the library's await of it then really resumes, and a missing <c>ConfigureAwait(false)</c> posts to the
/// caller's context (<c>CountingSynchronizationContext</c>). The other calls complete at once, so the awaits before the late one run on
/// the caller's context and each <c>ConfigureAwait</c> on the way can be checked. Everything else is the inner stream's.
/// </summary>
internal sealed class YieldingStream : Stream
{
    // A constructor, not a primary one: IDisposableAnalyzers sees the stream it owns only through a field.
    private readonly Stream _inner;
    private readonly YieldSchedule _schedule;

    public YieldingStream(Stream inner, YieldSchedule schedule)
    {
        _inner = inner;
        _schedule = schedule;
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
        => Later(() => _inner.Read(buffer, offset, count), cancellationToken);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => Later(() =>
        {
            _inner.Write(buffer, offset, count);
            return 0;
        }, cancellationToken);

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => new(Later(() => _inner.Read(buffer.Span), cancellationToken));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        => new(Later(() =>
        {
            _inner.Write(buffer.Span);
            return 0;
        }, cancellationToken));
#endif

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the stream passed to its constructor: callers such as BinaryDayWriter dispose only the wrapper.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _inner.Dispose();
        base.Dispose(disposing);
    }

    // The late call waits for the schedule's release, which comes once the call under test has returned its task
    // (YieldSchedule.CountPostsAsync), so a late call made on the caller's context is never complete when it is awaited; every other
    // call completes at once.
    private Task<T> Later<T>(Func<T> operation, CancellationToken cancellationToken)
    {
        if (!_schedule.Next())
            return Task.FromResult(operation());

        return Task.Run(async () =>
        {
            await _schedule.Released.ConfigureAwait(false);
            return operation();
        }, cancellationToken);
    }
}
