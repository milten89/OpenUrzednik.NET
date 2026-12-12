using System.Globalization;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    // GetTempPath ends with a separator; concatenation, not Path.Combine (CodeQL cs/path-combine).
    private static readonly string RootedDirectory = Path.GetTempPath() + "white-list-flat-file";

    [Fact]
    public void Validate_Defaults_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(() => new WhiteListFlatFileOptions().Validate());
    }

    [Fact]
    public void Validate_ValidValues_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions
        {
            DownloadUrl = "https://mirror.example.com/plikplaski",
            WorkDirectory = RootedDirectory,
            Timeout = TimeSpan.FromMinutes(5),
            HotCacheMaxDays = 1,
            ColdCacheMaxFiles = 0,
        };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Fact]
    public void Validate_InvalidDownloadUrl_ThrowsArgumentExceptionForDownloadUrl()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DownloadUrl = "http://wykazpodatnikowvat.mf.gov.pl/plikplaski/" };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.DownloadUrl));
        exception.Message.ShouldStartWith("Invalid MF White List flat file url scheme: ");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("white-list")]
    [InlineData("relative/white-list")]
    public void Validate_WorkDirectoryNotRooted_ThrowsArgumentExceptionForWorkDirectory(string workDirectory)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { WorkDirectory = workDirectory };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.WorkDirectory));
        exception.Message.ShouldStartWith("Invalid MF White List flat file work directory: ");
    }

    [Fact]
    public void Validate_InvalidTimeout_ThrowsArgumentExceptionForTimeout()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { Timeout = TimeSpan.Zero };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.Timeout));
        exception.Message.ShouldStartWith("Invalid MF White List flat file timeout: ");
    }

    [Fact]
    public void Validate_InfiniteTimeout_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_HotCacheMaxDaysBelowOne_ThrowsArgumentExceptionForHotCacheMaxDays(int days)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { HotCacheMaxDays = days };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.HotCacheMaxDays));
        exception.Message.ShouldStartWith($"Invalid MF White List flat file hot cache size: {days.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 day.");
    }

    [Fact]
    public void Validate_HotCacheMaxDaysNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { HotCacheMaxDays = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file hot cache size: -1. It must be at least 1 day.");
    }

    [Fact]
    public void Validate_ColdCacheMaxFilesNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { ColdCacheMaxFiles = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file cold cache size: -1. It must be 0 (cache off) or more.");
    }

    [Fact]
    public void Validate_ColdCacheMaxFilesNegative_ThrowsArgumentExceptionForColdCacheMaxFiles()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { ColdCacheMaxFiles = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.ColdCacheMaxFiles));
        exception.Message.ShouldStartWith("Invalid MF White List flat file cold cache size: -1. It must be 0 (cache off) or more.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Validate_HotCacheMaxDaysAtLeastOne_DoesNotThrow(int days)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { HotCacheMaxDays = days };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }
}
