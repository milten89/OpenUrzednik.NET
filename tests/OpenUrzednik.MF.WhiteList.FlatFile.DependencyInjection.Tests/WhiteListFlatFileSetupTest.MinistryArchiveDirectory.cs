using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileSetupTest
{
    [Fact]
    public void MinistryArchiveDirectory_LocalApplicationData_IsOriginalsBesideTheColdCache()
    {
        // Arrange
        var localApplicationData = Path.GetTempPath();

        // Act
        var directory = WhiteListFlatFileSetup.MinistryArchiveDirectory(localApplicationData);

        // Assert: the disk archive store's default cold cache is "cold" in the same folder.
        directory.ShouldBe(Path.Join(localApplicationData, "OpenUrzednik", "MF.WhiteList.FlatFile", "originals"));
    }

    [Fact]
    public void MinistryArchiveDirectory_NoLocalApplicationData_ReturnsNull()
    {
        // Act
        var directory = WhiteListFlatFileSetup.MinistryArchiveDirectory(string.Empty);

        // Assert: the store's constructor then throws its own exception, which names the option to set.
        directory.ShouldBeNull();
    }
}
