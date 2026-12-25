using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

// The package's Convert.ToHexStringLower for net8.0 and netstandard2.0 (the checksum errors' hex). The tests run on every target, so
// on .NET 10 they pin the behaviour the polyfill copies.
public class ConvertPolyfillsTest
{
    [Fact]
    public void ToHexStringLower_EveryNibble_IsLowercaseHex()
    {
        // Act
        var text = Convert.ToHexStringLower([0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0x9A, 0x00, 0xFF]);

        // Assert
        text.ShouldBe("0123456789abcdef9a00ff");
    }

    [Fact]
    public void ToHexStringLower_Empty_IsEmpty()
    {
        // Act & Assert
        Convert.ToHexStringLower([]).ShouldBe("");
    }
}
