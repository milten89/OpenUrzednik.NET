using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MaxMinistryArchiveDays_Default_IsThirty()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MaxMinistryArchiveDays.ShouldBe(30);
    }
}
