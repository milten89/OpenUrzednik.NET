using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void ColdCacheMaxFiles_Default_IsThirty()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().ColdCacheMaxFiles.ShouldBe(30);
    }
}
