using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class Sha512SumTest
{
    [Theory]
    [InlineData("")]
    [InlineData("  20191121.json\n")]
    [InlineData(" *20191121.json")]
    [InlineData("\t20191121.json")]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void TryParse_ChecksumAndSeparator_ReadsTheChecksum(string rest)
    {
        // Arrange
        var hash = new byte[Sha512Sum.HashLength];

        // Act
        var parsed = Sha512Sum.TryParse(Utf8(ArchiveFixtures.JsonSha512 + rest), hash);

        // Assert
        parsed.ShouldBeTrue();
        FlatFileSamples.Hex(hash).ShouldBe(ArchiveFixtures.JsonSha512);
    }

    [Fact]
    public void TryParse_UppercaseHex_ReadsTheChecksum()
    {
        // Arrange
        var hash = new byte[Sha512Sum.HashLength];

        // Act
        var parsed = Sha512Sum.TryParse(Utf8(ArchiveFixtures.JsonSha512.ToUpperInvariant()), hash);

        // Assert
        parsed.ShouldBeTrue();
        FlatFileSamples.Hex(hash).ShouldBe(ArchiveFixtures.JsonSha512);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("0")]
    [InlineData("-20191121.json")]
    public void TryParse_MoreDigitsOrNoSeparator_IsFalse(string rest)
    {
        // Act & Assert
        Sha512Sum.TryParse(Utf8(ArchiveFixtures.JsonSha512 + rest), new byte[Sha512Sum.HashLength]).ShouldBeFalse();
    }

    [Fact]
    public void TryParse_TooShort_IsFalse()
    {
        // Act & Assert: 127 digits.
        Sha512Sum.TryParse(Utf8(ArchiveFixtures.JsonSha512.Substring(1)), new byte[Sha512Sum.HashLength]).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(127)]
    public void TryParse_NotHex_IsFalse(int index)
    {
        // Arrange
        var text = Utf8(ArchiveFixtures.JsonSha512 + "\n");
        text[index] = (byte)'g';

        // Act & Assert
        Sha512Sum.TryParse(text, new byte[Sha512Sum.HashLength]).ShouldBeFalse();
    }
}
