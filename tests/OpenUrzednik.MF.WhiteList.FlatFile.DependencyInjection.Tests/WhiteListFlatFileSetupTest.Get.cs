using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

public sealed partial class WhiteListFlatFileSetupTest
{
    [Fact]
    public void Get_DefaultSetup_AsksTheContainerWithoutAKey()
    {
        // Arrange
        var setup = new WhiteListFlatFileSetup("OpenUrzednik.MF.WhiteList.FlatFile", serviceKey: null);
        var service = new object();
        var provider = new PlainServiceProvider(service);

        // Act
        var resolved = setup.Get<object>(provider);

        // Assert: the default setup works in a container that has no keyed services.
        resolved.ShouldBeSameAs(service);
    }

    // A container that implements only IServiceProvider, so a keyed lookup on it throws.
    private sealed class PlainServiceProvider(object service) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(object) ? service : null;
    }
}
