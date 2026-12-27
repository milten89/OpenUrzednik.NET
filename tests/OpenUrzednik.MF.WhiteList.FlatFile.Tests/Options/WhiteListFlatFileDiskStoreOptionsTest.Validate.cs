using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Options;

public sealed partial class WhiteListFlatFileDiskStoreOptionsTest
{
    [Fact]
    public void Validate_Defaults_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(() => new WhiteListFlatFileDiskStoreOptions().Validate());
    }

    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Keep)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public void Validate_DamagedDayDefined_DoesNotThrow(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskStoreOptions { Directory = Path.Join(Path.GetTempPath(), "disk-store"), DamagedDay = damagedDay };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Validate_DamagedDayUndefined_ThrowsArgumentOutOfRangeException(int value)
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskStoreOptions { DamagedDay = (WhiteListFlatFileDamagedDay)value };

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileDiskStoreOptions.DamagedDay));
        exception.ActualValue.ShouldBe((WhiteListFlatFileDamagedDay)value);
    }

    [Fact]
    public void Validate_ReadMethodMemoryMapped_DoesNotThrow()
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskStoreOptions { ReadMethod = WhiteListFlatFileReadMethod.MemoryMapped };

        // Act & Assert
        Should.NotThrow(sut.Validate);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Validate_ReadMethodUndefined_ThrowsArgumentOutOfRangeException(int value)
    {
        // Arrange
        var sut = new WhiteListFlatFileDiskStoreOptions { ReadMethod = (WhiteListFlatFileReadMethod)value };

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(sut.Validate);

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileDiskStoreOptions.ReadMethod));
        exception.ActualValue.ShouldBe((WhiteListFlatFileReadMethod)value);
    }
}
