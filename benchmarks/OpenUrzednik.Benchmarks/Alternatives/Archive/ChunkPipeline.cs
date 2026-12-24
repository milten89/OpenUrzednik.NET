using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

#if !NET
using OpenUrzednik.MF.WhiteList.FlatFile;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>
/// A bounded pipeline (#464, steps 8 to 10): one producer thread reads a stream into a fixed pool of buffers and hands each filled
/// buffer to every consumer, in order; a buffer goes back to the pool once every consumer has released it. The pool bounds the memory
/// (<c>depth × blockLength</c>) and stops the producer when the slowest consumer lags. Disposing it cancels the producer.
/// </summary>
internal sealed class ChunkPipeline : IDisposable
{
    // Borrowed: the caller opened the stream and disposes it; the pipeline only reads it, on its producer thread.
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The source stream belongs to the caller, who disposes it after the pipeline.")]
    private readonly Stream _source;
    private readonly BlockingCollection<byte[]> _free;
    private readonly BlockingCollection<Chunk>[] _queues;
    private readonly CancellationTokenSource _cancel = new();
    private readonly Task _producer;

    internal ChunkPipeline(Stream source, int blockLength, int depth, int consumers)
    {
        _source = source;
        _free = new BlockingCollection<byte[]>(depth);
        for (var i = 0; i < depth; i++)
            _free.Add(new byte[blockLength]);
        _queues = new BlockingCollection<Chunk>[consumers];
        for (var i = 0; i < consumers; i++)
            _queues[i] = new BlockingCollection<Chunk>(depth);
        _producer = Task.Factory.StartNew(Produce, _cancel.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>The next chunk for <paramref name="consumer"/>, or null at the end (the producer's exception, if it failed).</summary>
    internal Chunk? Take(int consumer)
    {
        foreach (var chunk in _queues[consumer].GetConsumingEnumerable())
            return chunk;
        // The end: rethrow what stopped the producer, if anything did.
        _producer.GetAwaiter().GetResult();
        return null;
    }

    internal void Release(Chunk chunk)
    {
        if (Interlocked.Decrement(ref chunk.Pending) == 0 && !_free.IsAddingCompleted)
            _free.Add(chunk.Buffer);
    }

    public void Dispose()
    {
        _cancel.Cancel();
        _free.CompleteAdding();
        try
        {
            _producer.Wait();
        }
        catch (AggregateException exception) when (exception.InnerException is OperationCanceledException or InvalidOperationException)
        {
            // Stopped by this Dispose while it waited for a free buffer.
        }

        _cancel.Dispose();
        _free.Dispose();
        foreach (var queue in _queues)
            queue.Dispose();
    }

    private void Produce()
    {
        try
        {
            while (true)
            {
                var buffer = _free.Take(_cancel.Token);
                var length = 0;
                int read;
                while (length < buffer.Length && (read = _source.Read(buffer, length, buffer.Length - length)) != 0)
                    length += read;
                if (length == 0)
                    break;
                var chunk = new Chunk(buffer, length, _queues.Length);
                foreach (var queue in _queues)
                    queue.Add(chunk, _cancel.Token);
                if (length < buffer.Length)
                    break;
            }
        }
        finally
        {
            foreach (var queue in _queues)
                queue.CompleteAdding();
        }
    }

    internal sealed class Chunk(byte[] buffer, int length, int consumers)
    {
        // A field: Interlocked needs one.
        internal int Pending = consumers;

        internal byte[] Buffer { get; } = buffer;

        internal int Length { get; } = length;
    }
}

/// <summary>One consumer's view of a <see cref="ChunkPipeline"/> as a read-only stream.</summary>
internal sealed class PipelineReadStream(ChunkPipeline pipeline, int consumer) : Stream
{
    private ChunkPipeline.Chunk? _chunk;
    private int _offset;
    private bool _ended;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (count == 0 || _ended)
            return 0;
        if (_chunk is null || _offset == _chunk.Length)
        {
            if (_chunk is not null)
                pipeline.Release(_chunk);
            _chunk = pipeline.Take(consumer);
            _offset = 0;
            if (_chunk is null)
            {
                _ended = true;
                return 0;
            }
        }

        var length = Math.Min(count, _chunk.Length - _offset);
        Buffer.BlockCopy(_chunk.Buffer, _offset, buffer, offset, length);
        _offset += length;
        return length;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => Task.FromResult(Read(buffer, offset, count));

#if NET
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray<byte>(buffer, out var segment))
            return new ValueTask<int>(Read(segment.Array!, segment.Offset, segment.Count));
        var copy = new byte[buffer.Length];
        var read = Read(copy, 0, copy.Length);
        copy.AsSpan(0, read).CopyTo(buffer.Span);
        return new ValueTask<int>(read);
    }
#endif

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && _chunk is not null)
        {
            pipeline.Release(_chunk);
            _chunk = null;
        }

        base.Dispose(disposing);
    }
}

/// <summary>The next <paramref name="length"/> bytes of a stream, then its end; the rest stays unread in the inner stream.</summary>
internal sealed class LimitedReadStream(Stream inner, long length) : Stream
{
    private readonly long _length = length;
    private long _remaining = length;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position { get => _length - _remaining; set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_remaining == 0)
            return 0;
        var read = inner.Read(buffer, offset, (int)Math.Min(count, _remaining));
        if (read == 0)
            throw new EndOfStreamException("The archive's block ends inside an entry.");
        _remaining -= read;
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (_remaining == 0)
            return 0;
        var read = await inner.ReadAsync(buffer.AsMemory(offset, (int)Math.Min(count, _remaining)), cancellationToken).ConfigureAwait(false);
        if (read == 0)
            throw new EndOfStreamException("The archive's block ends inside an entry.");
        _remaining -= read;
        return read;
    }

#if NET
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_remaining == 0)
            return 0;
        var read = await inner.ReadAsync(buffer.Slice(0, (int)Math.Min(buffer.Length, _remaining)), cancellationToken).ConfigureAwait(false);
        if (read == 0)
            throw new EndOfStreamException("The archive's block ends inside an entry.");
        _remaining -= read;
        return read;
    }
#endif

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
/// A write-behind wrapper of the day file (#464, steps 9 and 10): writes are copied into blocks that a background task writes in
/// order, at most <c>depth</c> blocks behind. Setting <see cref="Position"/> or disposing waits until every block is written. Only
/// what <c>BinaryDayWriter</c> does with its file is supported: sequential writes, a position set before and after them.
/// </summary>
internal sealed class WriteBehindStream : Stream
{
    private readonly Stream _inner;
    private readonly int _blockLength;
    private readonly int _depth;
    private BlockingCollection<(byte[] Buffer, int Length, long Position)> _queue;
    private BlockingCollection<byte[]> _free;
    private Task _writer;
    private byte[] _block;
    private int _fill;
    private long _blockStart;

    internal WriteBehindStream(Stream inner, int blockLength, int depth)
    {
        _inner = inner;
        _blockLength = blockLength;
        _depth = depth;
        (_queue, _free, _writer) = Start();
        _block = _free.Take();
    }

    public override bool CanRead => false;

    public override bool CanSeek => true;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _blockStart + _fill;
        set
        {
            Drain(restart: true);
            _blockStart = value;
        }
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        while (count != 0)
        {
            var chunk = Math.Min(count, _blockLength - _fill);
            Buffer.BlockCopy(buffer, offset, _block, _fill, chunk);
            _fill += chunk;
            offset += chunk;
            count -= chunk;
            if (_fill == _blockLength)
                Hand();
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Write(buffer, offset, count);
        return Task.CompletedTask;
    }

#if NET
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (System.Runtime.InteropServices.MemoryMarshal.TryGetArray(buffer, out var segment))
            Write(segment.Array!, segment.Offset, segment.Count);
        else
            Write(buffer.ToArray(), 0, buffer.Length);
        return default;
    }
#endif

    public override void Flush()
    {
        Drain(restart: true);
        _inner.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The wrapper owns the file stream passed to its constructor: BinaryDayWriter disposes only the wrapper.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Drain(restart: false);
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private (BlockingCollection<(byte[], int, long)>, BlockingCollection<byte[]>, Task) Start()
    {
        var queue = new BlockingCollection<(byte[] Buffer, int Length, long Position)>(_depth);
        var free = new BlockingCollection<byte[]>(_depth + 1);
        for (var i = 0; i <= _depth; i++)
            free.Add(new byte[_blockLength]);
        var inner = _inner;
        var writer = Task.Factory.StartNew(() =>
        {
            foreach (var (buffer, length, position) in queue.GetConsumingEnumerable())
            {
                inner.Position = position;
                inner.Write(buffer, 0, length);
                free.Add(buffer);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return (queue, free, writer);
    }

    private void Hand()
    {
        _queue.Add((_block, _fill, _blockStart));
        _blockStart += _fill;
        _fill = 0;
        _block = _free.Take();
    }

    // Writes what is pending and waits for it; a new background task takes the next writes.
    private void Drain(bool restart)
    {
        if (_fill != 0)
        {
            _queue.Add((_block, _fill, _blockStart));
            _blockStart += _fill;
            _fill = 0;
        }

        _queue.CompleteAdding();
        _writer.GetAwaiter().GetResult();
        _queue.Dispose();
        _free.Dispose();
        if (!restart)
            return;
        (_queue, _free, _writer) = Start();
        _block = _free.Take();
    }
}
