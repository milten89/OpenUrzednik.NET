using System.Globalization;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;

public sealed class WhiteListFlatFileDiskArchiveStoreOptionsTest
{
    [Fact]
    public void Validate_Defaults_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(new WhiteListFlatFileDiskArchiveStoreOptions().Validate);
    }

    [Fact]
    public void Validate_RootedDirectoryAndOneGigabyte_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskArchiveStoreOptions { Directory = Path.GetTempPath(), MaxTotalBytes = 1_000_000_000 };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cold")]
    [InlineData("relative/cold")]
    public void Validate_DirectoryNotRooted_ThrowsArgumentExceptionForDirectory(string directory)
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskArchiveStoreOptions { Directory = directory };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileDiskArchiveStoreOptions.Directory));
        exception.Message.ShouldStartWith("Invalid MF White List flat file disk archive store directory: it must be a rooted path.");
    }

    [Fact]
    public void Validate_SizeLimitBelowOneGigabyte_ThrowsArgumentExceptionForMaxTotalBytes()
    {
        // Arrange
        using var _ = new CultureScope("pl-PL");
        var sut = new WhiteListFlatFileDiskArchiveStoreOptions { MaxTotalBytes = 999_999_999 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileDiskArchiveStoreOptions.MaxTotalBytes));
        exception.Message.ShouldStartWith(string.Create(CultureInfo.InvariantCulture,
            $"Invalid MF White List flat file disk archive store size limit: 999999999 bytes. It must be at least 1 GB (1000000000 bytes)."));
    }
}
