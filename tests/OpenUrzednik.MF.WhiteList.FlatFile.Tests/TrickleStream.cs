namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// A read-only stream over bytes that returns at most <c>chunk</c> bytes per read, as a network or a slow disk may, and counts the
/// reads. Optionally it ends early (a truncated file) or throws <c>failure</c> on a read that starts at <c>failAt</c> or later.
/// </summary>
internal sealed class TrickleStream(byte[] bytes, int chunk, int? endAt = null, IOException? failure = null, long failAt = 0) : Stream
{
    private long _position;

    public int Reads { get; private set; }

    public bool Disposed { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => bytes.Length;

    public override long Position
    {
        get => _position;
        set => _position = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        Reads++;
        if (failure is not null && _position >= failAt)
            throw failure;
        var end = endAt ?? bytes.Length;
        var length = (int)Math.Max(0, Math.Min(Math.Min(count, chunk), end - _position));
        Array.Copy(bytes, _position, buffer, offset, length);
        _position += length;
        return length;
    }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => bytes.Length + offset,
    };

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        Disposed = true;
        base.Dispose(disposing);
    }
}
