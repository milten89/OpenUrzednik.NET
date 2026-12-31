using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The ministry's archive of 14.12.2026 without its data (#576): the headers of <c>Fixtures/real-day-headers.bin</c> (the start header,
/// the packed file list and the next header, <c>Fixtures/PROVENANCE.md</c>) at their offsets in a seekable read-only stream of the
/// archive's length, 249,743,096 bytes, zeros elsewhere, taking no more memory than the headers.
/// </summary>
internal sealed class RealDayArchive : Stream
{
    /// <summary>The day the archive holds.</summary>
    internal static readonly DateOnly Day = new(2026, 12, 14);

    /// <summary>The unpacked file list: 174 bytes with this CRC-32.</summary>
    internal const int FileListLength = 174;

    internal const uint FileListCrc = 0x1271FEEB;

    // The packed file list in the fixture, after the start header: 127 bytes.
    private const int PackSize = 127;

    private readonly byte[] _headers;
    private readonly long _packStart;
    private readonly long _nextHeaderStart;
    private readonly long _length;

    private RealDayArchive(byte[] headers)
    {
        _headers = headers;
        var nextHeaderOffset = (long)BinaryPrimitives.ReadUInt64LittleEndian(headers.AsSpan(12));
        _nextHeaderStart = SevenZipStartHeader.Length + nextHeaderOffset;
        _packStart = _nextHeaderStart - PackSize;
        _length = _nextHeaderStart + (headers.Length - SevenZipStartHeader.Length - PackSize);
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position { get; set; }

    /// <summary>The start header (32 bytes).</summary>
    internal byte[] StartHeader => _headers.AsSpan(0, SevenZipStartHeader.Length).ToArray();

    /// <summary>The archive's headers, read from the fixture.</summary>
    internal static RealDayArchive Open() => new(ArchiveFixtures.Bytes("real-day-headers.bin"));

    /// <summary>The packed header, as the decoder checks it.</summary>
    internal SevenZipPackedHeader.PackedHeader PackedHeader()
    {
        var nextHeader = _headers.AsSpan(SevenZipStartHeader.Length + PackSize);
        return SevenZipPackedHeader.Check(nextHeader, nextHeader.Length, (ulong)(_nextHeaderStart - SevenZipStartHeader.Length));
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = (int)Math.Max(0, Math.Min(count, _length - Position));
        for (var i = 0; i < read; i++)
            buffer[offset + i] = ByteAt(Position + i);
        Position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
        => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => Position + offset,
            _ => _length + offset,
        };

    public override void Flush() { }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private byte ByteAt(long position)
    {
        if (position < SevenZipStartHeader.Length)
            return _headers[position];
        if (position >= _packStart && position < _nextHeaderStart)
            return _headers[SevenZipStartHeader.Length + (position - _packStart)];
        if (position >= _nextHeaderStart)
            return _headers[SevenZipStartHeader.Length + PackSize + (position - _nextHeaderStart)];
        return 0;
    }
}
