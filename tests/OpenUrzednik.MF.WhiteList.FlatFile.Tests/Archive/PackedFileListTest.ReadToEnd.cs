using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PackedFileListTest
{
    // A stream whose reads return one byte at most and refuse a count beyond the end of the buffer, as Stream.Read's contract does.
    private sealed class OneByteStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count > buffer.Length - offset)
                throw new ArgumentException("The count goes beyond the end of the buffer.", nameof(count));

            return base.Read(buffer, offset, Math.Min(count, 1));
        }
    }

    [Fact]
    public void ReadToEnd_ReadsOfOneByte_FillsTheFileListAskingOnlyForWhatIsLeft()
    {
        // Arrange
        byte[] data = [1, 2, 3, 4, 5];
        using var entry = new OneByteStream(data);
        var fileList = new byte[data.Length];

        // Act
        var read = PackedFileList.ReadToEnd(entry, fileList);

        // Assert
        read.ShouldBe(data.Length);
        fileList.ShouldBe(data);
    }

    [Fact]
    public void ReadToEnd_EntryShorterThanTheFileList_ReturnsWhatItHas()
    {
        // Arrange
        using var entry = new OneByteStream([1, 2, 3]);
        var fileList = new byte[5];

        // Act
        var read = PackedFileList.ReadToEnd(entry, fileList);

        // Assert
        read.ShouldBe(3);
        fileList.ShouldBe([1, 2, 3, 0, 0]);
    }
}
