using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void GetHashCode_EqualHashes_IsEqual()
    {
        // Arrange
        var left = Create((0, 1), (40, 2));
        var right = Create((0, 1), (40, 2));

        // Act & Assert
        left.GetHashCode().ShouldBe(right.GetHashCode());
    }

    [Fact]
    public void GetHashCode_DifferentFirstBytes_Differs()
    {
        // Arrange
        var left = Create((0, 1));
        var right = Create((0, 2));

        // Act & Assert
        left.GetHashCode().ShouldNotBe(right.GetHashCode());
    }
}
