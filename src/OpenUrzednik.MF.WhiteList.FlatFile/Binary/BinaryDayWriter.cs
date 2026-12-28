using System.Buffers;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Writes a binary day file (<see cref="BinaryDayFormat"/>) as the hashes stream in: each list once, in either order, then
/// <see cref="CompleteAsync"/> adds the indexes, the masks, the block table and the header with its checksum (#506): the table's
/// XXH3-64 of each block is computed from the bytes as they are written. The active list is written in place; an
/// exempt list that comes first goes to a side file and is copied after the active list on completion. A writer disposed before it
/// completes deletes what it wrote.
/// </summary>
/// <remarks>
/// The file's bytes are copied into one <see cref="BlockLength"/>-byte buffer and written a block at a time, at offsets aligned to the
/// block (the first block stops short by the header's length, which is left for the end), not in the decoder's small batches: the
/// benchmark of #464 (step 7, #484) found that faster on every target, for one more block of memory. The file is the same bytes
/// either way.
/// It checks the order through each list's <see cref="SortedHashScanner"/>; the caller reads it after each write and stops at the first
/// hash out of order. I/O failures of the work directory propagate (ADR-0027). The completed file is flushed to the disk, so a store that
/// renamed it into place finds the whole file after a power loss, not one with a valid header over data the disk never got (#498).
/// </remarks>
internal sealed class BinaryDayWriter : IDisposable
{
    /// <summary>The length of the blocks the file is written in (1 MiB, #484).</summary>
    internal const int BlockLength = 1 << 20;

    private const int CopyBufferLength = BinaryDayFormat.IndexLength;

    private readonly string _path;
    private readonly Func<Stream, Stream> _wrap;
    private readonly FileStream _disk;
    private readonly Stream _file;
    private readonly BlockTableBuilder _blocks = new(0);
    private readonly int _blockLength;
    private byte[]? _block;
    private Stream? _side;
    private Stream? _target;
    private SortedHashScanner? _scanner;
    private int _fill;
    private int _limit;
    private bool _completed;

    /// <param name="path">The new file; it must not exist yet.</param>
    /// <param name="wrap">Wraps each file stream the writer opens (the identity in production).</param>
    /// <param name="blockLength">The length of the blocks written, a multiple of the header's length and more than it (<see cref="BlockLength"/> in production).</param>
    internal BinaryDayWriter(string path, Func<Stream, Stream> wrap, int blockLength = BlockLength)
        : this(path, wrap, CreateFile, blockLength)
    {
    }

    /// <param name="path">The new file; it must not exist yet.</param>
    /// <param name="wrap">Wraps each file stream the writer opens (the identity in production).</param>
    /// <param name="create">Creates the new file, failing when it exists (<see cref="CreateFile"/> in production).</param>
    /// <param name="blockLength">The length of the blocks written, a multiple of the header's length and more than it (<see cref="BlockLength"/> in production).</param>
    internal BinaryDayWriter(string path, Func<Stream, Stream> wrap, Func<string, FileStream> create, int blockLength = BlockLength)
    {
        _path = path;
        _wrap = wrap;
        _blockLength = blockLength;
        _limit = blockLength - BinaryDayFormat.HeaderLength;
        // A writer that fails to start is never disposed: it closes and deletes its new file itself, and the exception goes on.
        var delete = false;
        try
        {
            using var guard = new DisposeGuard<FileStream>(create(path));

            // The new file is this writer's (one that already existed isn't): a failure from here deletes it, once the guard closed it.
            delete = true;
            _disk = guard.Value;
            _file = wrap(guard.Value);
            _file.Position = BinaryDayFormat.HeaderLength;
            guard.Release();
            delete = false;
        }
        finally
        {
            if (delete)
                DeleteQuietly(path);
        }

        // Rented last, so a constructor that fails has nothing to return; Dispose returns it.
        _block = ArrayPool<byte>.Shared.Rent(blockLength);
    }

    internal SortedHashScanner Active { get; } = new();

    internal SortedHashScanner Exempt { get; } = new();

    /// <summary>Starts the active list; the hashes of the next <see cref="WriteAsync"/> calls belong to it.</summary>
    internal void BeginActive()
    {
        _scanner = Active;
        _target = _file;
    }

    /// <summary>
    /// Starts the exempt list. It goes after the active list: in place when the active list came first, else in a side file that
    /// <see cref="CompleteAsync"/> copies there.
    /// </summary>
    internal void BeginExempt()
    {
        if (_scanner is null)
        {
            using var guard = new DisposeGuard<FileStream>(new FileStream(_path + ".exempt", FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.Asynchronous | FileOptions.DeleteOnClose));
            _side = _wrap(guard.Value);
            guard.Release();
            _target = _side;
        }

        _scanner = Exempt;
    }

    /// <summary>Writes whole hashes (64 bytes each) of the list begun last.</summary>
    internal async ValueTask WriteAsync(byte[] hashes, int offset, int length, CancellationToken cancellationToken)
    {
        // A write that only fills the block doesn't reach the file, which would notice a cancellation: the writer does.
        cancellationToken.ThrowIfCancellationRequested();
        var target = _target!;
        _scanner!.Add(hashes.AsSpan(offset, length));
        if (target == _file)
            await AppendAsync(hashes, offset, length, cancellationToken).ConfigureAwait(false);
        else
            await target.WriteAsync(hashes.AsMemory(offset, length), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Adds the indexes, the masks, the zeros up to the block table, the table and the header; both lists must have begun.</summary>
    internal async Task<BinaryDayInfo> CompleteAsync(DateOnly date, int transformationCount, IReadOnlyList<string> masks, CancellationToken cancellationToken)
    {
        var buffer = new byte[CopyBufferLength];
        var side = _side;
        if (side is not null)
        {
            side.Position = 0;
            int read;
            while ((read = await side.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) != 0)
                await AppendAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
        }

        Active.WriteIndex(buffer);
        await AppendAsync(buffer, 0, BinaryDayFormat.IndexLength, cancellationToken).ConfigureAwait(false);
        Exempt.WriteIndex(buffer);
        await AppendAsync(buffer, 0, BinaryDayFormat.IndexLength, cancellationToken).ConfigureAwait(false);

        for (var i = 0; i < masks.Count; i++)
            Encoding.ASCII.GetBytes(masks[i], 0, BinaryDayFormat.MaskLength, buffer, i * BinaryDayFormat.MaskLength);
        await AppendAsync(buffer, 0, masks.Count * BinaryDayFormat.MaskLength, cancellationToken).ConfigureAwait(false);

        // The zeros up to the table complete the last block, then the table follows the blocks it covers.
        var headerFields = new BinaryDayHeader(date, transformationCount, Active.Count, Exempt.Count, masks.Count);
        var layout = headerFields.Layout;
        var padding = (int)(layout.TableOffset - layout.MasksEnd);
        Array.Clear(buffer, 0, padding);
        await AppendAsync(buffer, 0, padding, cancellationToken).ConfigureAwait(false);
        await FlushBlockAsync(cancellationToken).ConfigureAwait(false);
        var table = _blocks.ToTable();
        await _file.WriteAsync(table.AsMemory(), cancellationToken).ConfigureAwait(false);

        // The file is unbuffered (buffer size 1), so each block reaches the operating system before the header is written last.
        var header = new byte[BinaryDayFormat.HeaderLength];
        headerFields.Write(header);
        BlockTable.Checksum(header, table, header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength));
        _file.Position = 0;
        await _file.WriteAsync(header.AsMemory(), cancellationToken).ConfigureAwait(false);

        // Then the whole file goes from the operating system's cache to the disk (FlushFileBuffers, fsync), before any store can rename
        // it into place (#498).
#pragma warning disable CA1849 // FlushAsync empties only the stream's own buffer, not the operating system's; .NET has no asynchronous flush to the disk.
        _disk.Flush(flushToDisk: true);
#pragma warning restore CA1849

        _completed = true;
        return new BinaryDayInfo(date, transformationCount, Active.Count, Exempt.Count, masks);
    }

    /// <summary>
    /// Closes the file; one that didn't complete is deleted. Dispose doesn't throw (CA1065), so a failed decode returns its error and a
    /// cancellation its exception: a file the operating system won't delete yet stays in the work directory for a later clean-up.
    /// </summary>
    public void Dispose()
    {
        _side?.Dispose();
        _file.Dispose();

        // Returned here, not after the last write: a write that is cancelled or fails leaves the writer to its Dispose, and the block
        // isn't needed once the file is closed. The pool may hand out a longer array than asked for, so the block's length is _blockLength.
        var block = _block;
        _block = null;
        if (block is not null)
            ArrayPool<byte>.Shared.Return(block);

        if (_completed)
            return;

        DeleteQuietly(_path);
    }

    // Doesn't throw (CA1065 for Dispose; the constructor's own exception goes on): a file the operating system won't delete yet is
    // left for a later clean-up of the work directory.
    // Closes and deletes a file the writer opened but never took over.
    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left for a later clean-up of the work directory.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for a later clean-up of the work directory.
        }
    }

    private static FileStream CreateFile(string path)
        => new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);

    // Copies the bytes into the block, which goes to the file each time it is full: the first one is short by the header's length, so the
    // next start at multiples of the block's.
    private async ValueTask AppendAsync(byte[] bytes, int offset, int length, CancellationToken cancellationToken)
    {
        while (length != 0)
        {
            var take = Math.Min(length, _limit - _fill);
            Buffer.BlockCopy(bytes, offset, _block!, _fill, take);
            _fill += take;
            offset += take;
            length -= take;
            if (_fill == _limit)
                await FlushBlockAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask FlushBlockAsync(CancellationToken cancellationToken)
    {
        if (_fill == 0)
            return;

        _blocks.Append(_block!.AsSpan(0, _fill));
        await _file.WriteAsync(_block.AsMemory(0, _fill), cancellationToken).ConfigureAwait(false);
        _fill = 0;
        _limit = _blockLength;
    }
}
