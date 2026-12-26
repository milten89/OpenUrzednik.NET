using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void DamagedArchive_Default_IsRedownload()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().DamagedArchive.ShouldBe(WhiteListFlatFileDamagedArchive.Redownload);
    }
}
