using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void CopyTo_LongerDestination_WritesOnlyTheFirstSixtyFourBytes()
    {
        // Arrange
        var bytes = HashOf((0, 1), (7, 2), (8, 3), (63, 4));
        var destination = Enumerable.Repeat((byte)0xEE, 70).ToArray();

        // Act
        WhiteListFlatFileHash.FromBytes(bytes).CopyTo(destination);

        // Assert
        destination.Take(64).ShouldBe(bytes);
        destination.Skip(64).ShouldAllBe(b => b == 0xEE);
    }

    [Fact]
    public void CopyTo_ShorterDestination_ThrowsArgumentException()
    {
        // Arrange
        var hash = Create((0, 1));

        // Act & Assert
        Should.Throw<ArgumentException>(() => hash.CopyTo(new byte[63])).ParamName.ShouldBe("destination");
    }

    [Fact]
    public void CopyTo_ExactDestination_WritesTheHash()
    {
        // Arrange
        var bytes = HashOf((5, 9), (60, 8));
        var destination = new byte[64];

        // Act
        WhiteListFlatFileHash.FromBytes(bytes).CopyTo(destination);

        // Assert
        destination.ShouldBe(bytes);
    }
}
