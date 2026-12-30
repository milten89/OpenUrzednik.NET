using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileSetupTest
{
    [Fact]
    public void MinistryArchiveStoreOptionsName_Setup_IsTheClientNameAndTheRole()
    {
        // Arrange
        var setup = new WhiteListFlatFileSetup("OpenUrzednik.MF.WhiteList.FlatFile:tenant", "tenant");

        // Act
        var name = setup.MinistryArchiveStoreOptionsName;

        // Assert: no role ends with "/" and another role, so two setups' names never meet.
        name.ShouldBe("OpenUrzednik.MF.WhiteList.FlatFile:tenant/ministry-archive-store");
    }
}
