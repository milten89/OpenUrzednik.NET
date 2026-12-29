using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// A bounded pipeline of blocks between one producer and one consumer (#487): the producer takes a free block, fills it and hands it
/// to the consumer; the consumer takes the blocks in order and releases each one back to the pool. The pool of <c>depth</c> blocks
/// bounds the memory (<c>depth × blockLength</c>) and stops the producer when the consumer lags. The threads belong to the caller; this
/// type only passes the blocks.
/// </summary>
/// <remarks>
/// <para>
/// How it ends. <see cref="Complete"/> is the end of the blocks: the consumer reads the blocks that are left, then <see cref="Take"/>
/// returns <see langword="null"/>. <see cref="Fail"/> is the producer's exception: the consumer reads the blocks that are left, then
/// <see cref="Take"/> throws that same exception instance, so a failure is never read as a plain end. A failure that comes after
/// <see cref="Complete"/> (the entry that follows the blocks) doesn't change what the consumer reads; it is for
/// <see cref="ThrowIfFailed"/>. <see cref="Stop"/> wakes every blocked call with an <see cref="OperationCanceledException"/>, as does
/// cancelling the caller's token, and <see cref="Take"/> throws the caller's cancellation with the caller's token, as the single
/// stream does. A stop or a cancellation ends the blocks as cut short, so the consumer never reads a cut JSON as its end, even when
/// the producer, cancelled, completes the pipeline before the cancellation's own end does.
/// </para>
/// <para>
/// <c>BlockingCollection</c> on every target: <c>System.Threading.Channels</c> would be a package on netstandard2.0 (ADR-0024). The
/// consumer waits in its consuming enumerator, which has no timeout and no token: the end of the queue, which a stop or a cancellation
/// also brings, is what wakes it.
/// </para>
/// </remarks>
internal sealed class ChunkPipeline : IDisposable
{
    private readonly BlockingCollection<Chunk> _free;
    private readonly BlockingCollection<Chunk> _published;
    private readonly IEnumerator<Chunk> _blocks;
    private readonly CancellationTokenSource _stop;
    private readonly CancellationToken _callerToken;
    private readonly CancellationTokenRegistration _stopped;
    private readonly object _endLock = new();
    private volatile Exception? _failure;
    private bool _ended;
    private volatile bool _blocksComplete;

    /// <summary>Creates the pool of <paramref name="depth"/> blocks of <paramref name="blockLength"/> bytes.</summary>
    /// <param name="blockLength">The size of one block.</param>
    /// <param name="depth">The number of blocks in the pool, so the most in flight.</param>
    /// <param name="cancellationToken">The caller's token; cancelling it stops the pipeline like <see cref="Stop"/>.</param>
    internal ChunkPipeline(int blockLength, int depth, CancellationToken cancellationToken)
    {
        _callerToken = cancellationToken;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _free = new BlockingCollection<Chunk>(depth);
        for (var i = 0; i < depth; i++)
            _free.Add(new Chunk(blockLength), CancellationToken.None);
        _published = new BlockingCollection<Chunk>();
        _blocks = _published.GetConsumingEnumerable(CancellationToken.None).GetEnumerator();

        // Last: a token cancelled already runs this at once. The blocks end cut short, which wakes a consumer waiting for one.
        _stopped = _stop.Token.Register(() => End(blocksComplete: false));
    }

    /// <summary>Takes a free block, waiting for the consumer to release one when all are in flight.</summary>
    /// <exception cref="OperationCanceledException">The pipeline was stopped, or its token cancelled.</exception>
    internal Chunk Rent() => _free.Take(_stop.Token);

    /// <summary>Hands the first <paramref name="length"/> bytes of a rented block to the consumer.</summary>
    /// <exception cref="OperationCanceledException">The pipeline was stopped, or its token cancelled.</exception>
    internal void Publish(Chunk chunk, int length)
    {
        chunk.Length = length;

        // Under the end's lock: a stop's end, on the thread that stops, completes the queue, and an add that checked the token just
        // before would throw InvalidOperationException instead. The cancellation sets the token before it runs that end, so the
        // check here sees it once the end took the lock; and the add can't block with the lock held, since the queue has no bound.
        lock (_endLock)
        {
            _stop.Token.ThrowIfCancellationRequested();
            _published.Add(chunk, CancellationToken.None);
        }
    }

    /// <summary>
    /// Ends the blocks: the consumer reads what is left, then sees the end. Does nothing after another end. On a pipeline that is
    /// stopped or cancelled the blocks end cut short.
    /// </summary>
    internal void Complete() => End(blocksComplete: !IsStopped);

    /// <summary>Whether the pipeline was stopped or the caller's token cancelled.</summary>
    internal bool IsStopped => _stop.Token.IsCancellationRequested;

    /// <summary>
    /// Records the producer's exception: the consumer reads what is left, then <see cref="Take"/> throws it, unless <see cref="Complete"/>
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

    /// <summary>Takes the next block, waiting for the producer: <see langword="null"/> at the end of the blocks.</summary>
    /// <exception cref="OperationCanceledException">The pipeline was stopped, or its token cancelled: with the caller's token when the
    /// caller cancelled.</exception>
    internal Chunk? Take()
    {
        // A stopped pipeline hands out nothing more, not even the blocks that are left.
        ThrowIfCanceled();

        // Waits for the producer with no timeout; false once the queue is complete and empty.
        if (_blocks.MoveNext())
            return _blocks.Current;

        // A producer that failed, a stop or a cancellation ended the queue before the end of the blocks.
        if (!_blocksComplete)
        {
            ThrowIfCanceled();
            ThrowIfFailed();
        }

        return null;
    }

    /// <summary>Gives a block back to the pool.</summary>
    internal void Release(Chunk chunk) => _free.Add(chunk);

    /// <summary>Wakes every call that waits for a block and makes the later ones throw <see cref="OperationCanceledException"/>.</summary>
    internal void Stop() => _stop.Cancel();

    public void Dispose()
    {
        // First: it waits for a cancellation's end that is running, which uses the queue.
        // Stryker disable once Statement : equivalent, the registration is on the pipeline's own source, disposed below, so no cancellation reaches it after Dispose; disposing it first only waits for one that is running
        _stopped.Dispose();
        // Stryker disable once Statement : equivalent, its linked source registers only with the queue's internal source, which nothing outside the pipeline holds
        _blocks.Dispose();
        _stop.Dispose();
        _free.Dispose();
        _published.Dispose();
    }

    // The caller's cancellation with the caller's token, as the single stream throws it; then a stop. A disposed pipeline throws
    // ObjectDisposedException here (the source's Token).
    private void ThrowIfCanceled()
    {
        _callerToken.ThrowIfCancellationRequested();
        _stop.Token.ThrowIfCancellationRequested();
    }

    private void End(bool blocksComplete)
    {
        // The producer and a cancellation can end the blocks at once: the first end wins.
        lock (_endLock)
        {
            if (_ended)
                return;

            // Before the queue completes, so a consumer that sees it complete sees both.
            _ended = true;
            _blocksComplete = blocksComplete;
            _published.CompleteAdding();
        }
    }

    /// <summary>One block: its buffer and how much of it holds data.</summary>
    internal sealed class Chunk(int blockLength)
    {
        internal byte[] Buffer { get; } = new byte[blockLength];

        internal int Length { get; set; }
    }
}
