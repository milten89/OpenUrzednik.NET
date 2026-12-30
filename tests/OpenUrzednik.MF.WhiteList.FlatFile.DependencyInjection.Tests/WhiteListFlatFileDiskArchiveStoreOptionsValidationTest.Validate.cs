using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileDiskArchiveStoreOptionsValidationTest
{
    [Fact]
    public void Validate_ValidOptions_Succeeds()
    {
        // Act
        var result = new WhiteListFlatFileDiskArchiveStoreOptionsValidation().Validate("archive", new WhiteListFlatFileDiskArchiveStoreOptions());

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_InvalidOptions_FailsWithTheOptionsMessage()
    {
        // Act
        var result = new WhiteListFlatFileDiskArchiveStoreOptionsValidation().Validate("archive", new WhiteListFlatFileDiskArchiveStoreOptions { Directory = "relative" });

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldStartWith("Invalid MF White List flat file disk archive store directory: it must be a rooted path.");
    }
}
