using Microsoft.Extensions.DependencyInjection;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileDailyRefreshRegistrationTest
{
    [Fact]
    public void IsRegistered_MarkerRegisteredAsAnotherService_IsFalse()
    {
        // Arrange: only a descriptor of the marker's own type counts, whatever instance another service holds.
        var services = new ServiceCollection();
        services.AddSingleton<object>(new WhiteListFlatFileDailyRefreshRegistration(serviceKey: null));

        // Act
        var registered = WhiteListFlatFileDailyRefreshRegistration.IsRegistered(services, serviceKey: null);

        // Assert
        registered.ShouldBeFalse();
    }
}
