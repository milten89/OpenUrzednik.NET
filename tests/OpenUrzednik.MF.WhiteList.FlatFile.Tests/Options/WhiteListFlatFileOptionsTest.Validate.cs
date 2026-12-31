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
            MaxStoreDays = 1,
            MaxArchiveDays = 0,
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
    public void Validate_MaxStoreDaysBelowOne_ThrowsArgumentExceptionForMaxStoreDays(int days)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxStoreDays = days };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaxStoreDays));
        exception.Message.ShouldStartWith($"Invalid MF White List flat file hot store size: {days.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 day.");
    }

    [Fact]
    public void Validate_MaxStoreDaysNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaxStoreDays = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file hot store size: -1. It must be at least 1 day.");
    }

    [Fact]
    public void Validate_MaxArchiveDaysNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaxArchiveDays = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file archive store size: -1. It must be 0 (cold cache off) or more.");
    }

    [Fact]
    public void Validate_MaxArchiveDaysNegative_ThrowsArgumentExceptionForMaxArchiveDays()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxArchiveDays = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaxArchiveDays));
        exception.Message.ShouldStartWith("Invalid MF White List flat file archive store size: -1. It must be 0 (cold cache off) or more.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Validate_MaxDownloadResumesZeroOrMore_DoesNotThrow(int resumes)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxDownloadResumes = resumes };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Fact]
    public void Validate_MaxDownloadResumesNegative_ThrowsArgumentExceptionForMaxDownloadResumes()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaxDownloadResumes = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert: the number formatted invariantly, not with the culture's minus sign
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaxDownloadResumes));
        exception.Message.ShouldStartWith("Invalid MF White List flat file download resume limit: -1. It must be 0 (no resume) or more.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Validate_MaxStoreDaysAtLeastOne_DoesNotThrow(int days)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxStoreDays = days };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Fact]
    public void Validate_MaxMinistryArchiveDaysOne_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxMinistryArchiveDays = 1 };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MaxMinistryArchiveDaysBelowOne_ThrowsArgumentExceptionForMaxMinistryArchiveDays(int files)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxMinistryArchiveDays = files };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaxMinistryArchiveDays));
        exception.Message.ShouldStartWith(
            $"Invalid MF White List flat file ministry archive store size: {files.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 day.");
    }

    [Fact]
    public void Validate_MaxMinistryArchiveDaysNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaxMinistryArchiveDays = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file ministry archive store size: -1. It must be at least 1 day.");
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
    public void Validate_MaxMaskCandidateThreadsAtLeastOne_DoesNotThrow(int parallelism)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxMaskCandidateThreads = parallelism };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MaxMaskCandidateThreadsBelowOne_ThrowsArgumentExceptionForMaxMaskCandidateThreads(int parallelism)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { MaxMaskCandidateThreads = parallelism };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.MaxMaskCandidateThreads));
        exception.Message.ShouldStartWith(
            $"Invalid MF White List flat file mask candidate thread limit: {parallelism.ToString(CultureInfo.InvariantCulture)}. It must be at least 1 thread.");
    }

    [Fact]
    public void Validate_MaxMaskCandidateThreadsNegativeInACultureWithAnotherMinusSign_FormatsTheNumberInvariantly()
    {
        // Arrange
        using var _ = new CultureScope("sv-SE");
        var sut = new WhiteListFlatFileOptions { MaxMaskCandidateThreads = -1 };

        // Act
        var exception = Should.Throw<ArgumentException>(sut.Validate);

        // Assert
        exception.Message.ShouldStartWith("Invalid MF White List flat file mask candidate thread limit: -1. It must be at least 1 thread.");
    }

    [Fact]
    public void Validate_DecodeMethodNotSet_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DecodeMethod = null };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(WhiteListFlatFileDecodeMethod.SingleStream)]
    [InlineData(WhiteListFlatFileDecodeMethod.Pipelined)]
    public void Validate_DecodeMethodDefined_DoesNotThrow(WhiteListFlatFileDecodeMethod method)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DecodeMethod = method };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Validate_DecodeMethodUndefined_ThrowsArgumentOutOfRangeException(int value)
    {
        // Arrange
        var sut = new WhiteListFlatFileOptions { DecodeMethod = (WhiteListFlatFileDecodeMethod)value };

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileOptions.DecodeMethod));
        exception.ActualValue.ShouldBe((WhiteListFlatFileDecodeMethod)value);
        exception.Message.ShouldStartWith("Invalid MF White List flat file decode method.");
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
