namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Reads one list of a <see cref="WhiteListFlatFileDay"/> in its sorted order, from a position, in batches of the caller's size
/// (ADR-0027). Each reader is independent: a store may read a list again, read both lists in parallel, or open a new reader at
/// <see cref="Position"/> to resume after a failure. One reader isn't safe for concurrent calls.
/// </summary>
/// <remarks>
/// <see cref="ReadAsync"/> is an exception to the library's results (ADR-0002, ADR-0027): it reads the library's own working file,
/// once per batch of an import, so it returns the number of hashes and an I/O failure throws.
/// </remarks>
public sealed class WhiteListFlatFileHashReader : IDisposable
{
    internal const int DefaultBufferLength = 1024 * WhiteListFlatFileHash.Size;

    private readonly Func<Stream> _open;
    private readonly long _offset;
    private readonly long _count;
    private readonly int _bufferLength;
    private Stream? _stream;
    private byte[]? _buffer;
    private int _start;
    private int _end;

    // The bytes of the list not read from the file yet.
    private long _fileBytesLeft;

    // Set while a read runs: a read that threw may have taken hashes into the buffer that it never returned.
    private bool _interrupted;
    private bool _disposed;

    internal WhiteListFlatFileHashReader(string path, long listOffset, long count, long startIndex)
        : this(() => OpenFile(path), listOffset, count, startIndex, DefaultBufferLength) { }

    internal WhiteListFlatFileHashReader(Func<Stream> open, long listOffset, long count, long startIndex, int bufferLength)
    {
        _open = open;
        _offset = listOffset;
        _count = count;
        _bufferLength = bufferLength;
        Position = startIndex;
    }

    /// <summary>
    /// Gets the position in the list of the next hash <see cref="ReadAsync"/> returns: the start index at first, the list's count at its
    /// end.
    /// </summary>
    public long Position { get; private set; }

    /// <summary>
    /// Reads the next hashes of the list into <paramref name="buffer"/>, as many as fit or as the list still has.
    /// </summary>
    /// <param name="buffer">Where to put the hashes; its length is the batch size.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The number of hashes read: less than the buffer's length only at the end of the list, 0 when the list has no more
    /// (or the buffer is empty).</returns>
    /// <exception cref="ObjectDisposedException">The reader was disposed.</exception>
    /// <exception cref="IOException">The working file can't be read (e.g. it was deleted with the day, or a disk failed);
    /// <see cref="Position"/> stays at the first hash not returned, so a new reader, or this one, resumes there (this one opens the
    /// file again on its next read).</exception>
    /// <exception cref="UnauthorizedAccessException">The working file can't be opened.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public ValueTask<int> ReadAsync(Memory<WhiteListFlatFileHash> buffer, CancellationToken cancellationToken = default)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(WhiteListFlatFileHashReader));

        var wanted = (int)Math.Min(buffer.Length, _count - Position);
        if (wanted == 0)
            return new ValueTask<int>(0);

        if (_interrupted)
            Restart();
        return ReadCoreAsync(buffer.Slice(0, wanted), cancellationToken);
    }

    /// <summary>Closes the reader's handle of the working file.</summary>
    public void Dispose()
    {
        _disposed = true;
        _stream?.Dispose();
    }

    // After a read that threw, the next one starts again at Position, the first hash not returned, so nothing buffered then is skipped.
    // The local file's handle closes synchronously, as in Dispose.
    private void Restart()
    {
        _stream!.Dispose();
        _stream = null;
    }

    private static FileStream OpenFile(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.Asynchronous);

    private async ValueTask<int> ReadCoreAsync(Memory<WhiteListFlatFileHash> destination, CancellationToken cancellationToken)
    {
        // The token reaches the stream's reads; hashes already buffered are returned without one.
        if (_stream is null)
        {
            var stream = _open();
            stream.Position = _offset + (Position * WhiteListFlatFileHash.Size);
            _buffer = new byte[_bufferLength];
            _start = 0;
            _end = 0;
            _fileBytesLeft = (_count - Position) * WhiteListFlatFileHash.Size;
            _stream = stream;
        }

        _interrupted = true;
        var done = 0;
        while (done != destination.Length)
        {
            // Whole hashes buffered, not a byte comparison: a boundary mutant of `< Size` would only read ahead earlier (ADR-0020).
            if ((_end - _start) / WhiteListFlatFileHash.Size == 0)
                await FillAsync(cancellationToken).ConfigureAwait(false);
            done += Decode(destination.Span.Slice(done));
        }

        // Position moves only by what the caller gets: a read that throws leaves it at the first hash not returned.
        _interrupted = false;
        Position += done;
        return done;
    }

    // Moves what is left of the buffer to its start and reads until it holds at least one whole hash.
    private async ValueTask FillAsync(CancellationToken cancellationToken)
    {
        var buffer = _buffer!;
        var left = _end - _start;
        buffer.AsSpan(_start, left).CopyTo(buffer);
        _start = 0;
        _end = left;

        // Never past the list: what the buffer holds plus what is still on file.
        var limit = (int)Math.Min(_bufferLength, left + _fileBytesLeft);
        while (_end < WhiteListFlatFileHash.Size)
        {
            var read = await _stream!.ReadAsync(buffer.AsMemory(_end, limit - _end), cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new EndOfStreamException("The flat file's working file ends before the list does.");
            _end += read;
            _fileBytesLeft -= read;
        }
    }

    private int Decode(Span<WhiteListFlatFileHash> destination)
    {
        var count = Math.Min(destination.Length, (_end - _start) / WhiteListFlatFileHash.Size);
        var bytes = _buffer.AsSpan(_start, count * WhiteListFlatFileHash.Size);
        for (var i = 0; i < count; i++)
            destination[i] = WhiteListFlatFileHash.FromBytes(bytes.Slice(i * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size));

        _start += count * WhiteListFlatFileHash.Size;
        return count;
    }
}
