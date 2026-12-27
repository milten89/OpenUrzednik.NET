using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public void Ctor_NoOptions_UsesTheDefaultDirectoryWithoutCreatingIt()
    {
        // Arrange
        var expected = DayDirectory.DefaultDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        var existed = Directory.Exists(expected);

        // Act
        using var store = new WhiteListFlatFileDiskStore();
        using var withNull = new WhiteListFlatFileDiskStore(options: null);

        // Assert
        store.Days.Directory.ShouldBe(expected);
        withNull.Days.Directory.ShouldBe(expected);
        Directory.Exists(expected).ShouldBe(existed);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("relative")]
    public void Ctor_DirectoryNotRooted_ThrowsArgumentException(string directory)
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory }))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileDiskStoreOptions.Directory));
    }

    [Fact]
    public void Ctor_DamagedDayUndefined_ThrowsArgumentOutOfRangeException()
    {
        // Act & Assert
        Should.Throw<ArgumentOutOfRangeException>(() => new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { DamagedDay = (WhiteListFlatFileDamagedDay)7 }))
            .ParamName.ShouldBe(nameof(WhiteListFlatFileDiskStoreOptions.DamagedDay));
    }

    [Fact]
    public void Ctor_ReadMethodUndefined_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(
            () => new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { ReadMethod = (WhiteListFlatFileReadMethod)7 }));

        // Assert
        exception.ParamName.ShouldBe(nameof(WhiteListFlatFileDiskStoreOptions.ReadMethod));
        exception.ActualValue.ShouldBe((WhiteListFlatFileReadMethod)7);
    }

    [Fact]
    public void Ctor_ReadMethodMemoryMapped_DoesNotThrow()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act & Assert
        Should.NotThrow(() =>
        {
            using var store = new WhiteListFlatFileDiskStore(
                new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath, ReadMethod = WhiteListFlatFileReadMethod.MemoryMapped });
        });
    }
}
