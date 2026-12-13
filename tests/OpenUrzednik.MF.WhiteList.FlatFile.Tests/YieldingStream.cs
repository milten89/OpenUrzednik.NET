namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// Wraps a stream so that its async reads and writes complete later on the thread pool: the library's awaits then really resume, and a
/// missing <c>ConfigureAwait(false)</c> posts to the caller's context (<c>CountingSynchronizationContext</c>). With a
/// <see cref="YieldSchedule"/>, only the scheduled call is late and the others complete at once, so the awaits before it run on the
/// caller's context and each <c>ConfigureAwait</c> on the way can be checked. Everything else is the inner stream's.
/// </summary>
internal sealed class YieldingStream(Stream inner, YieldSchedule? schedule = null) : Stream
{
    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void SetLength(long value) => inner.SetLength(value);

    public override void Flush() => inner.Flush();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => Later(() => inner.Read(buffer, offset, count), cancellationToken);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => Later(() =>
        {
            inner.Write(buffer, offset, count);
            return 0;
        }, cancellationToken);

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => new(Later(() => inner.Read(buffer.Span), cancellationToken));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        => new(Later(() =>
        {
            inner.Write(buffer.Span);
            return 0;
        }, cancellationToken));
#endif

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }

    // A short delay first, so the task is never complete when the caller awaits it; or at once, when the schedule says so.
    private Task<T> Later<T>(Func<T> operation, CancellationToken cancellationToken)
    {
        if (schedule?.Next() == false)
            return Task.FromResult(operation());

        return Task.Run(async () =>
        {
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            return operation();
        }, cancellationToken);
    }
}
