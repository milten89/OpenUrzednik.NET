using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MaxDownloadResumes_Default_IsThree()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MaxDownloadResumes.ShouldBe(3);
    }
}
