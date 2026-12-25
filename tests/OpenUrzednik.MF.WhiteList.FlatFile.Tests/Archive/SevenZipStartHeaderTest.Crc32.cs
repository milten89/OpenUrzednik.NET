using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    [Theory]
    [InlineData("", 0x00000000u)]
    [InlineData("123456789", 0xCBF43926u)]   // the CRC-32 check value
    [InlineData("The quick brown fox jumps over the lazy dog", 0x414FA339u)]
    public void Crc32_KnownInput_IsTheStandardValue(string input, uint expected)
    {
        // Act & Assert
        SevenZipStartHeader.Crc32(Encoding.ASCII.GetBytes(input)).ShouldBe(expected);
    }
}
