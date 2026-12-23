using System.Security.Cryptography;
using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Writer;

/// <summary>How <see cref="CoalescingDayWriter"/> opens and writes its file.</summary>
public enum WriterMode
{
    /// <summary>An unbuffered <see cref="FileStream"/> (as the package's), written in whole blocks at aligned offsets.</summary>
    Coalesced,

    /// <summary>
    /// The file created with <c>FileStreamOptions.PreallocationSize</c> (the upper bound the JSON's length gives) and written with
    /// <c>RandomAccess.WriteAsync</c> at aligned offsets, then cut to its length (.NET only).
    /// </summary>
    Preallocated,

    /// <summary>As <see cref="Coalesced"/>, opened with <see cref="FileOptions.WriteThrough"/>: each block reaches the disk before the next.</summary>
    WriteThrough,
}

/// <summary>
/// A prototype of the binary day writer (#464, step 7): the same file as the package's <see cref="BinaryDayWriter"/> (format v1, the
/// same SHA-256), but the decoder's small batches are copied into one block and written a block at a time, at offsets aligned to the
/// block. Only the order the ministry's JSON has (the active list first) is prototyped; the package's side file for an exempt list
/// that comes first is left as it is.
/// </summary>
internal sealed class CoalescingDayWriter : IDisposable
{
    private readonly FileStream _file;
    private readonly WriterMode _mode;
    private readonly byte[] _block;
    private readonly IncrementalHash _sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly string _path;
    private SortedHashScanner? _scanner;
    private int _fill;
    private long _position = BinaryDayFormat.HeaderLength;
    private bool _completed;

    internal CoalescingDayWriter(string path, WriterMode mode, int blockLength, long preallocationSize)
    {
        _path = path;
        _mode = mode;
        _block = new byte[blockLength];
        switch (mode)
        {
            case WriterMode.Preallocated:
#if NET
                _file = new FileStream(path, new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    BufferSize = 0,
                    Options = FileOptions.Asynchronous,
                    PreallocationSize = preallocationSize,
                });
                break;
#else
                throw new NotSupportedException("Preallocation needs .NET (FileStreamOptions.PreallocationSize).");
#endif
            default:
                _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
                    FileOptions.Asynchronous | (mode == WriterMode.WriteThrough ? FileOptions.WriteThrough : FileOptions.None));
                break;
        }
    }

    internal SortedHashScanner Active { get; } = new();

    internal SortedHashScanner Exempt { get; } = new();

    /// <summary>The upper bound of a day file's length from its JSON's: each hash takes at least 130 bytes of JSON.</summary>
    internal static long Preallocation(long jsonLength)
        => BinaryDayFormat.HeaderLength + (jsonLength / 130 * WhiteListFlatFileHash.Size) + (2L * BinaryDayFormat.IndexLength)
            + ((long)FlatFileLimits.MaxMaskCount * BinaryDayFormat.MaskLength);

    internal void BeginActive() => _scanner = Active;

    internal void BeginExempt()
    {
        if (_scanner is null)
            throw new NotSupportedException("The prototype writes the active list first, as the ministry's JSON has it.");
        _scanner = Exempt;
    }

    internal async ValueTask WriteAsync(byte[] hashes, int offset, int length)
    {
        _scanner!.Add(hashes.AsSpan(offset, length));
        await AppendAsync(hashes, offset, length).ConfigureAwait(false);
    }

    internal async Task<BinaryDayInfo> CompleteAsync(DateOnly date, int transformationCount, IReadOnlyList<string> masks)
    {
        var index = new byte[BinaryDayFormat.IndexLength];
        Active.WriteIndex(index);
        await AppendAsync(index, 0, index.Length).ConfigureAwait(false);
        Exempt.WriteIndex(index);
        await AppendAsync(index, 0, index.Length).ConfigureAwait(false);
        var maskBytes = new byte[masks.Count * BinaryDayFormat.MaskLength];
        for (var i = 0; i < masks.Count; i++)
            Encoding.ASCII.GetBytes(masks[i], 0, BinaryDayFormat.MaskLength, maskBytes, i * BinaryDayFormat.MaskLength);
        await AppendAsync(maskBytes, 0, maskBytes.Length).ConfigureAwait(false);
        await FlushBlockAsync().ConfigureAwait(false);

        var header = new byte[BinaryDayFormat.HeaderLength];
        new BinaryDayHeader(date, transformationCount, Active.Count, Exempt.Count, masks.Count).Write(header);
        _sha.AppendData(header, 0, BinaryDayFormat.ChecksumOffset);
        _sha.GetHashAndReset().CopyTo(header, BinaryDayFormat.ChecksumOffset);
        await WriteAtAsync(header, header.Length, 0).ConfigureAwait(false);
        if (_mode == WriterMode.Preallocated)
            _file.SetLength(_position);

        _completed = true;
        return new BinaryDayInfo(date, transformationCount, Active.Count, Exempt.Count, masks);
    }

    public void Dispose()
    {
        _file.Dispose();
        _sha.Dispose();
        if (!_completed)
            File.Delete(_path);
    }

    private async ValueTask AppendAsync(byte[] bytes, int offset, int length)
    {
        _sha.AppendData(bytes, offset, length);
        while (length != 0)
        {
            var chunk = Math.Min(length, _block.Length - _fill);
            Buffer.BlockCopy(bytes, offset, _block, _fill, chunk);
            _fill += chunk;
            offset += chunk;
            length -= chunk;
            if (_fill == _block.Length)
                await FlushBlockAsync().ConfigureAwait(false);
        }
    }

    private async ValueTask FlushBlockAsync()
    {
        if (_fill == 0)
            return;
        await WriteAtAsync(_block, _fill, _position).ConfigureAwait(false);
        _position += _fill;
        _fill = 0;
    }

    private async ValueTask WriteAtAsync(byte[] bytes, int length, long offset)
    {
#if NET
        if (_mode == WriterMode.Preallocated)
        {
            await RandomAccess.WriteAsync(_file.SafeFileHandle, bytes.AsMemory(0, length), offset).ConfigureAwait(false);
            return;
        }
#endif
        _file.Position = offset;
#if NET
        await _file.WriteAsync(bytes.AsMemory(0, length)).ConfigureAwait(false);
#else
        await _file.WriteAsync(bytes, 0, length).ConfigureAwait(false);
#endif
    }
}
