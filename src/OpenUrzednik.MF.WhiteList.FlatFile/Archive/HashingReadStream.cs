using System.Security.Cryptography;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Reads an archive entry for the JSON decoder and adds every byte it reads to a hash, so the JSON is checked in the same pass as it
/// is decoded. Reads, the asynchronous ones included, call the entry's synchronous <see cref="Stream.Read(byte[], int, int)"/>.
/// </summary>
/// <remarks>
/// SharpCompress forces its own asynchronous 7z reads onto the synchronous ones, because its LZMA decoder's asynchronous path can
/// corrupt its state (<c>SevenZipArchive.SyncOnlyStream</c>, 0.50.12); the read API this package uses doesn't, so this stream does.
/// Decompression is work for the CPU either way. It doesn't own the entry's stream.
/// </remarks>
internal sealed class HashingReadStream(Stream inner, IncrementalHash hash) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        hash.AppendData(buffer, offset, read);
        return read;
    }

    // The decoder's reads on netstandard2.0 (through the polyfill of ReadAsync(Memory<byte>, …)).
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Read(buffer, offset, count));
    }

#if NET
    // The decoder's reads on .NET.
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var read = inner.Read(buffer.Span);
        hash.AppendData(buffer.Span.Slice(0, read));
        return new ValueTask<int>(read);
    }
#endif

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
