using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void Profile_Default_IsBalanced()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().Profile.ShouldBe(WhiteListFlatFileProfile.Balanced);
    }
}
