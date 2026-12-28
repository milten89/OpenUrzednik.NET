using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// A bounded pipeline of blocks between one producer and one or more consumers (#487): the producer takes a free block, fills it and
/// hands it to every consumer; each consumer takes the blocks in order and releases each one, and a block goes back to the pool once
/// every consumer has released it. The pool of <c>depth</c> blocks bounds the memory (<c>depth × blockLength</c>) and stops the producer
/// when the slowest consumer lags. The threads belong to the caller; this type only passes the blocks.
/// </summary>
/// <remarks>
/// <para>
/// How it ends. <see cref="Complete"/> is the end of the blocks: each consumer reads the blocks that are left, then
/// <see cref="Take"/> returns <see langword="null"/>. <see cref="Fail"/> is the producer's exception: each consumer reads the blocks
/// that are left, then <see cref="Take"/> throws that same exception instance, so a failure is never read as a plain end. A failure
/// that comes after <see cref="Complete"/> (the entry that follows the blocks) doesn't change what the consumers read; it is for
/// <see cref="ThrowIfFailed"/>. <see cref="Stop"/> wakes every blocked call with an <see cref="OperationCanceledException"/>, as does
/// cancelling the token the pipeline was given.
/// </para>
/// <para>
/// <c>BlockingCollection</c> on every target: <c>System.Threading.Channels</c> would be a package on netstandard2.0 (ADR-0024).
/// </para>
/// </remarks>
internal sealed class ChunkPipeline : IDisposable
{
    private readonly BlockingCollection<Chunk> _free;
    private readonly BlockingCollection<Chunk>[] _queues;
    private readonly CancellationTokenSource _stop;
    private readonly CancellationToken _token;
    private volatile Exception? _failure;
    private volatile bool _ended;
    private volatile bool _blocksComplete;

    /// <summary>Creates the pool of <paramref name="depth"/> blocks of <paramref name="blockLength"/> bytes.</summary>
    /// <param name="blockLength">The size of one block.</param>
    /// <param name="depth">The number of blocks in the pool, so the most in flight.</param>
    /// <param name="consumers">The number of consumers, which each see every block.</param>
    /// <param name="cancellationToken">The caller's token; cancelling it stops the pipeline like <see cref="Stop"/>.</param>
    internal ChunkPipeline(int blockLength, int depth, int consumers, CancellationToken cancellationToken)
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _token = _stop.Token;
        _free = new BlockingCollection<Chunk>(depth);
        for (var i = 0; i < depth; i++)
            _free.Add(new Chunk(blockLength), CancellationToken.None);
        _queues = new BlockingCollection<Chunk>[consumers];
        for (var i = 0; i < consumers; i++)
            _queues[i] = new BlockingCollection<Chunk>();
    }

    /// <summary>Takes a free block, waiting for the consumers to release one when all are in flight.</summary>
    /// <exception cref="OperationCanceledException">The pipeline was stopped, or its token cancelled.</exception>
    internal Chunk Rent() => _free.Take(_token);

    /// <summary>Hands the first <paramref name="length"/> bytes of a rented block to every consumer.</summary>
    internal void Publish(Chunk chunk, int length)
    {
        chunk.Length = length;
        chunk.Pending = _queues.Length;
        foreach (var queue in _queues)
            queue.Add(chunk, _token);
    }

    /// <summary>Ends the blocks: the consumers read what is left, then see the end. Does nothing after another end.</summary>
    internal void Complete() => End(blocksComplete: true);

    /// <summary>
    /// Records the producer's exception: the consumers read what is left, then <see cref="Take"/> throws it, unless <see cref="Complete"/>
    /// came first. <see cref="ThrowIfFailed"/> throws it either way.
    /// </summary>
    internal void Fail(Exception failure)
    {
        _failure = failure;
        End(blocksComplete: false);
    }

    /// <summary>Throws the producer's exception, the same instance, if <see cref="Fail"/> recorded one.</summary>
    internal void ThrowIfFailed()
    {
        var failure = _failure;
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>
    /// Takes the next block for <paramref name="consumer"/>, waiting for the producer: <see langword="null"/> at the end of the blocks.
    /// </summary>
    /// <exception cref="OperationCanceledException">The pipeline was stopped, or its token cancelled.</exception>
    internal Chunk? Take(int consumer)
    {
        // No timeout (Timeout.Infinite): false only when the queue is complete and empty.
        _queues[consumer].TryTake(out var chunk, Timeout.Infinite, _token);

        // A producer that failed before the end of the blocks didn't end them.
        if (chunk is null && !_blocksComplete)
            ThrowIfFailed();
        return chunk;
    }

    /// <summary>Gives a block back; once every consumer has, it returns to the pool.</summary>
    internal void Release(Chunk chunk)
    {
        if (Interlocked.Decrement(ref chunk.Pending) == 0)
            _free.Add(chunk);
    }

    /// <summary>Wakes every call that waits for a block and makes the later ones throw <see cref="OperationCanceledException"/>.</summary>
    internal void Stop() => _stop.Cancel();

    public void Dispose()
    {
        _stop.Dispose();
        _free.Dispose();
        foreach (var queue in _queues)
            queue.Dispose();
    }

    private void End(bool blocksComplete)
    {
        if (_ended)
            return;

        // Before the queues complete, so a consumer that sees them complete sees both.
        _ended = true;
        _blocksComplete = blocksComplete;
        foreach (var queue in _queues)
            queue.CompleteAdding();
    }

    /// <summary>One block: its buffer, how much of it holds data, and how many consumers haven't released it yet.</summary>
    internal sealed class Chunk(int blockLength)
    {
        // A field: Interlocked needs one.
        internal int Pending;

        internal byte[] Buffer { get; } = new byte[blockLength];

        internal int Length { get; set; }
    }
}
