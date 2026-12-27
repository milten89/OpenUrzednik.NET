using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MaxArchiveDays_Default_IsThirty()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MaxArchiveDays.ShouldBe(30);
    }
}
