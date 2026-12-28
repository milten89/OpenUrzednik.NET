using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MaxStoreDays_Default_IsTwo()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MaxStoreDays.ShouldBe(2);
    }
}
