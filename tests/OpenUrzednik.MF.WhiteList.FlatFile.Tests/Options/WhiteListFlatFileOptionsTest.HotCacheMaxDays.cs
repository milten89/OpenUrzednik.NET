using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void HotCacheMaxDays_Default_IsTwo()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().HotCacheMaxDays.ShouldBe(2);
    }
}
