using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void Key_AnyHash_IsTheFirstEightBytesBigEndian()
    {
        // Arrange
        var hash = Create((0, 0x01), (1, 0x02), (2, 0x03), (3, 0x04), (4, 0x05), (5, 0x06), (6, 0x07), (7, 0x08), (8, 0xFF), (63, 0xFF));

        // Act & Assert
        hash.Key.ShouldBe(0x0102_0304_0506_0708UL);
    }
}
