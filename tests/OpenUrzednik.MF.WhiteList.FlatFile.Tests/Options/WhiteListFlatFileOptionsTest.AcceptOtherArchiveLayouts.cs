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

    [Fact]
    public void Validate_OtherArchiveLayoutsAccepted_Passes()
    {
        // Arrange
        var options = new WhiteListFlatFileOptions { AcceptOtherArchiveLayouts = true };

        // Act & Assert
        Should.NotThrow(options.Validate);
    }
}
