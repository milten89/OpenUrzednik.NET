using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void Operators_SmallerAndGreater_CompareAsCompareTo()
    {
        // Arrange
        var small = Create((10, 1));
        var great = Create((10, 2));

        // Act & Assert
        (small < great).ShouldBeTrue();
        (great < small).ShouldBeFalse();
        (small <= great).ShouldBeTrue();
        (great <= small).ShouldBeFalse();
        (great > small).ShouldBeTrue();
        (small > great).ShouldBeFalse();
        (great >= small).ShouldBeTrue();
        (small >= great).ShouldBeFalse();
        (small == great).ShouldBeFalse();
        (small != great).ShouldBeTrue();
    }

    [Fact]
    public void Operators_EqualHashes_AreEqualAndNotOrdered()
    {
        // Arrange
        var left = Create((10, 1));
        var right = Create((10, 1));

        // Act & Assert
        (left == right).ShouldBeTrue();
        (left != right).ShouldBeFalse();
        (left < right).ShouldBeFalse();
        (left > right).ShouldBeFalse();
        (left <= right).ShouldBeTrue();
        (left >= right).ShouldBeTrue();
    }
}
