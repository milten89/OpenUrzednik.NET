using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void AcceptOtherArchiveLayouts_Default_IsFalse()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().AcceptOtherArchiveLayouts.ShouldBeFalse();
    }
}
