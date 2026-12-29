using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// The pipelined decode's block fill: SharpCompress's entry always fills what it is asked for, so these read it from an entry that
// returns a few bytes at a time, as a Stream may.
public sealed partial class ArchiveDecoderTest
{
    // An entry of `size` bytes (each one its index) that returns at most `most` bytes a read, and records each read's offset and count.
    private sealed class TrickleStream(int size, int most) : Stream
    {
        private int _position;

        public List<(int Offset, int Count)> Reads { get; } = [];

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => size;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Reads.Add((offset, count));
            var read = Math.Min(Math.Min(count, most), size - _position);
            for (var index = 0; index < read; index++)
                buffer[offset + index] = (byte)(_position + index);
            _position += read;
            return read;
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void FillBlock_EntryReturnsFewBytesAtATime_AsksForTheRestUntilTheBufferIsFull()
    {
        // Arrange
        using var entry = new TrickleStream(size: 100, most: 3);
        var buffer = new byte[10];

        // Act
        var length = ArchiveDecoder.FillBlock(entry, buffer);

        // Assert: four reads, each for what is left of the buffer, and no read for an empty rest.
        length.ShouldBe(10);
        buffer.ShouldBe([0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        entry.Reads.ShouldBe([(0, 10), (3, 7), (6, 4), (9, 1)]);
    }

    [Fact]
    public void FillBlock_EntryEndsBeforeTheBufferIsFull_ReturnsWhatWasRead()
    {
        // Arrange
        using var entry = new TrickleStream(size: 5, most: 3);
        var buffer = new byte[10];

        // Act
        var length = ArchiveDecoder.FillBlock(entry, buffer);

        // Assert: the read that finds the end is the last.
        length.ShouldBe(5);
        entry.Reads.ShouldBe([(0, 10), (3, 7), (5, 5)]);
    }
}
