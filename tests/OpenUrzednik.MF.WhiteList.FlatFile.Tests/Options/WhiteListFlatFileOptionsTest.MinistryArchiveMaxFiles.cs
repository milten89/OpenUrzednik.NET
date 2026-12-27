using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MinistryArchiveMaxFiles_Default_IsThirty()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MinistryArchiveMaxFiles.ShouldBe(30);
    }
}
