using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileRepairServiceTest
{
    [Fact]
    public async Task StartAsync_DamageSource_SubscribesBeforeItReturns()
    {
        // Act
        await StartAsync();

        // Assert
        _store.Subscriptions.ShouldBe(1);
        (Service.ExecuteTask is null).ShouldBeFalse();
    }

    [Fact]
    public async Task StartAsync_StoreThatReportsNoDamage_RunsNothing()
    {
        // Act
        await StartAsync(configureServices: services => services.AddSingleton<IWhiteListFlatFileStore>(Substitute.For<IWhiteListFlatFileStore>()));

        // Assert: stopping it is fine too.
        (Service.ExecuteTask is null).ShouldBeTrue();
        await Service.StopAsync(Token);
    }
}
