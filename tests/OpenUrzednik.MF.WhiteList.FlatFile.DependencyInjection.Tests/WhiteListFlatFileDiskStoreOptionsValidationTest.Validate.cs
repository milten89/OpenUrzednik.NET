using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileDiskStoreOptionsValidationTest
{
    [Fact]
    public void Validate_ValidOptions_Succeeds()
    {
        // Act
        var result = new WhiteListFlatFileDiskStoreOptionsValidation().Validate("store", new WhiteListFlatFileDiskStoreOptions { ReadMethod = WhiteListFlatFileReadMethod.RandomAccess });

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_InvalidOptions_FailsWithTheOptionsMessage()
    {
        // Act
        var result = new WhiteListFlatFileDiskStoreOptionsValidation().Validate("store", new WhiteListFlatFileDiskStoreOptions { Directory = "relative" });

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldStartWith("Invalid MF White List flat file disk store directory: it must be a rooted path.");
    }
}
