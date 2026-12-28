using System.Security.Cryptography;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// One consumer's view of a <see cref="ChunkPipeline"/> as a read-only stream: the JSON decoder reads the producer's blocks through it,
/// and, with a <paramref name="hash"/>, every block that is taken is added to the hash first, so the JSON is checked in the same
/// pass as it is decoded (<see cref="Sha512Placement.Inline"/>). Reads, the asynchronous ones included, wait on the calling thread for
/// the next block: the producer's own work, not this stream's, is the wait. It doesn't own the pipeline or the hash.
/// </summary>
internal sealed class PipelineReadStream(ChunkPipeline pipeline, int consumer, IncrementalHash? hash) : Stream
{
    private ChunkPipeline.Chunk? _chunk;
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

    /// <summary>
    /// Waits for the first block, which the producer publishes (even an empty one) once it has opened the JSON entry: <see langword="false"/>
    /// when the pipeline ended before that. Throws what <see cref="ChunkPipeline.Take"/> throws.
    /// </summary>
    internal bool TryBegin() => TakeChunk();

    public override int Read(byte[] buffer, int offset, int count) => ReadCore(buffer.AsSpan(offset, count));

    // The decoder's reads on netstandard2.0 (through the polyfill of ReadAsync(Memory<byte>, …)).
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ReadCore(buffer.AsSpan(offset, count)));
    }

#if NET
    public override int Read(Span<byte> buffer) => ReadCore(buffer);

    // The decoder's reads on .NET.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<int>(ReadCore(buffer.Span));
    }
#endif

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private int ReadCore(Span<byte> destination)
    {
        if (destination.IsEmpty)
            return 0;

        // A block that is read to its end (or empty) goes back, and the next one is taken, until one holds bytes or the blocks end.
        while (_chunk is null || _offset == _chunk.Length)
        {
            if (_chunk is not null)
            {
                pipeline.Release(_chunk);
                _chunk = null;
            }

            if (!TakeChunk())
                return 0;
        }

        var length = Math.Min(destination.Length, _chunk.Length - _offset);
        _chunk.Buffer.AsSpan(_offset, length).CopyTo(destination);
        _offset += length;
        return length;
    }

    private bool TakeChunk()
    {
        var chunk = pipeline.Take(consumer);
        _chunk = chunk;
        _offset = 0;
        if (chunk is null)
            return false;

        hash?.AppendData(chunk.Buffer, 0, chunk.Length);
        return true;
    }
}
