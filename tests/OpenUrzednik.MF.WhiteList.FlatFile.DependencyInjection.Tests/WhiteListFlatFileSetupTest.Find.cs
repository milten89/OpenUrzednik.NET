using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileSetupTest
{
    [Fact]
    public void Find_SeveralSetups_ReturnsTheOneOfTheName()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant");

        // Act
        var setup = WhiteListFlatFileSetup.Find(services, "OpenUrzednik.MF.WhiteList.FlatFile:tenant");

        // Assert
        setup.ShouldNotBeNull().ServiceKey.ShouldBe("tenant");
    }

    [Fact]
    public void Find_NoSetupOfTheName_ReturnsNull()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant");
        services.AddSingleton(new object());

        // Act
        var setup = WhiteListFlatFileSetup.Find(services, "OpenUrzednik.MF.WhiteList.FlatFile:TENANT");

        // Assert
        setup.ShouldBeNull();
    }

    [Fact]
    public void Find_SetupInstanceUnderAnotherServiceType_ReturnsNull()
    {
        // Arrange: only the registration of the setup's own type counts, whatever instance another descriptor holds.
        var services = new ServiceCollection();
        services.AddSingleton(typeof(IDisposable), new WhiteListFlatFileSetup("OpenUrzednik.MF.WhiteList.FlatFile", serviceKey: null));

        // Act
        var setup = WhiteListFlatFileSetup.Find(services, "OpenUrzednik.MF.WhiteList.FlatFile");

        // Assert
        setup.ShouldBeNull();
    }
}
