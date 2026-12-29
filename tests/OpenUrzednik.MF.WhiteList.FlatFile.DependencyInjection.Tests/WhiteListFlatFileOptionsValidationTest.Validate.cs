using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileOptionsValidationTest
{
    [Fact]
    public void Validate_ValidOptions_Succeeds()
    {
        // Act
        var result = new WhiteListFlatFileOptionsValidation().Validate(null, new WhiteListFlatFileOptions { MaxStoreDays = 3 });

        // Assert
        result.Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Validate_InvalidOptions_FailsWithTheOptionsMessage()
    {
        // Act
        var result = new WhiteListFlatFileOptionsValidation().Validate(null, new WhiteListFlatFileOptions { MaxStoreDays = 0 });

        // Assert
        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldStartWith("Invalid MF White List flat file hot store size: 0. It must be at least 1 day.");
    }
}
