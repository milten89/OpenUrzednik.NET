using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileSetupTest
{
    [Fact]
    public void ArchiveStoreOptionsName_Setup_IsTheClientNameAndTheRole()
    {
        // Arrange
        var setup = new WhiteListFlatFileSetup("OpenUrzednik.MF.WhiteList.FlatFile:tenant", "tenant");

        // Act
        var name = setup.ArchiveStoreOptionsName;

        // Assert: no role ends with "/" and another role, so two setups' names never meet.
        name.ShouldBe("OpenUrzednik.MF.WhiteList.FlatFile:tenant/archive-store");
    }
}
