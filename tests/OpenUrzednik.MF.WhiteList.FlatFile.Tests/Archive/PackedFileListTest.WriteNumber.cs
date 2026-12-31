using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PackedFileListTest
{
    [Theory]
    [InlineData(0U)]
    [InlineData(0x7FU)]        // the largest of one byte
    [InlineData(0x80U)]
    [InlineData(158U)]         // valid.7z's file list
    [InlineData(0x3FFFU)]      // the largest of two bytes
    [InlineData(0x4000U)]
    [InlineData(0x0B92U)]
    [InlineData(1U << 20)]     // the limits
    [InlineData(0x1FFFFFU)]    // the largest of three bytes
    [InlineData(0x123456U)]
    public void WriteNumber_LessThan2To21_WritesThe7zNumber(uint value)
    {
        // Arrange: a byte after it that stays as it was.
        var destination = new byte[4];
        destination.AsSpan().Fill(0xAB);

        // Act
        var length = PackedFileList.WriteNumber(destination, value);

        // Assert
        var expected = SevenZipPackedHeaderTest.Encode(value);
        length.ShouldBe(expected.Length);
        destination.AsSpan(0, length).ToArray().ShouldBe(expected);
        destination[length].ShouldBe((byte)0xAB);
        new SevenZipPackedHeader.Reader(destination.AsSpan(0, length)).Number().ShouldBe(value);
    }
}
