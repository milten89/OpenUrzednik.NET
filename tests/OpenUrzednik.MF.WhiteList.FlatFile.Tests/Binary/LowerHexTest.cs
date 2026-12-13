using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class LowerHexTest
{
    [Fact]
    public void ToString_EveryNibble_IsLowercaseHex()
    {
        // Act
        var text = LowerHex.ToString([0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0x9A, 0x00, 0xFF]);

        // Assert
        text.ShouldBe("0123456789abcdef9a00ff");
    }

    [Fact]
    public void ToString_Empty_IsEmpty()
    {
        // Act & Assert
        LowerHex.ToString([]).ShouldBe("");
    }
}
