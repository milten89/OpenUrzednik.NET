using System.Globalization;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    [Fact]
    public void MinistryArchiveMaxFiles_Default_IsThirty()
    {
        // Act & Assert
        new WhiteListFlatFileOptions().MinistryArchiveMaxFiles.ShouldBe(30);
    }

    [Fact]
    public void Validate_MinistryArchiveMaxFilesOne_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MinistryArchiveMaxFiles = 1 };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MinistryArchiveMaxFilesBelowOne_ThrowsArgumentExceptionForMinistryArchiveMaxFiles(int files)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MinistryArchiveMaxFiles = files };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MinistryArchiveMaxFiles));
        exception.Message.ShouldStartWith(
            $"Invalid MF White List flat file ministry archive count: {files.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 archive.");
    }

    [Fact]
    public void Validate_MinistryArchiveMaxFilesNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MinistryArchiveMaxFiles = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file ministry archive count: -1. It must be at least 1 archive.");
    }
}
