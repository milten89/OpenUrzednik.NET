using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void ValidatorSecondThread_Default_IsNullSoTheProfileDecides()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().ValidatorSecondThread.ShouldBeNull();
    }
}
