using System.Globalization;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileOptionsTest
{
    private static readonly string RootedDirectory = Path.Join(Path.GetTempPath(), "white-list-flat-file");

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

    [Theory]
    [InlineData(WhiteListFlatFileDamagedArchive.Redownload)]
    [InlineData(WhiteListFlatFileDamagedArchive.KeepPrevious)]
    public void Validate_DamagedArchiveDefined_DoesNotThrow(WhiteListFlatFileDamagedArchive damagedArchive)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DamagedArchive = damagedArchive };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Validate_DamagedArchiveUndefined_ThrowsArgumentOutOfRangeException(int value)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DamagedArchive = (WhiteListFlatFileDamagedArchive)value };

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.DamagedArchive));
        exception.ActualValue.ShouldBe((WhiteListFlatFileDamagedArchive)value);
        exception.Message.ShouldStartWith("Invalid MF White List flat file damaged-archive handling.");
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced)]
    [InlineData(WhiteListFlatFileProfile.Memory)]
    [InlineData(WhiteListFlatFileProfile.Speed)]
    public void Validate_ProfileDefined_DoesNotThrow(WhiteListFlatFileProfile profile)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { Profile = profile };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Validate_ProfileUndefined_ThrowsArgumentOutOfRangeException(int value)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { Profile = (WhiteListFlatFileProfile)value };

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.Profile));
        exception.ActualValue.ShouldBe((WhiteListFlatFileProfile)value);
        exception.Message.ShouldStartWith("Invalid MF White List flat file performance profile.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    public void Validate_MaskCandidateParallelismAtLeastOne_DoesNotThrow(int parallelism)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaskCandidateParallelism = parallelism };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MaskCandidateParallelismBelowOne_ThrowsArgumentExceptionForMaskCandidateParallelism(int parallelism)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaskCandidateParallelism = parallelism };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaskCandidateParallelism));
        exception.Message.ShouldStartWith(
            $"Invalid MF White List flat file mask candidate parallelism: {parallelism.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 thread.");
    }

    [Fact]
    public void Validate_MaskCandidateParallelismNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaskCandidateParallelism = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file mask candidate parallelism: -1. It must be at least 1 thread.");
    }
}
