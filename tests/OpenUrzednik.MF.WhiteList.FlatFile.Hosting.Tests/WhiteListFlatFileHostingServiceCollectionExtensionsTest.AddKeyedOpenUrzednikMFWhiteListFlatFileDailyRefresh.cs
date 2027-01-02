using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileHostingServiceCollectionExtensionsTest
{
    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_Key_RegistersTheRepairAndTheRefreshAndTheKeysFlatFile()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var returned = services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant");

        // Assert
        returned.ShouldBeSameAs(services);
        using var provider = services.BuildServiceProvider();
        SingleDailyRefresh(provider);
        provider.GetRequiredKeyedService<IWhiteListFlatFileRefresher>("tenant").ShouldBeOfType<WhiteListFlatFileRefresher>();
        provider.GetService<IWhiteListFlatFileRefresher>().ShouldBeNull();
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_TwoKeysAndTheDefault_RegisterTheirServicesEach()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("first");
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("second");
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetServices<IHostedService>().Count(service => service is WhiteListFlatFileDailyRefreshService).ShouldBe(3);
        provider.GetServices<IHostedService>().Count(service => service is WhiteListFlatFileRepairService).ShouldBe(3);
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_SameKeyTwice_RegistersTheServicesOnceAndAppliesBothConfigurations()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.MaxRefreshAttempts = 3);
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.RefreshTime = TimeSpan.FromHours(1));

        // Assert
        using var provider = services.BuildServiceProvider();
        SingleDailyRefresh(provider);
        var options = provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDailyRefreshOptions>>().Get("tenant");
        options.MaxRefreshAttempts.ShouldBe(3);
        options.RefreshTime.ShouldBe(TimeSpan.FromHours(1));
        provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDailyRefreshOptions>>().Get(Options.DefaultName).MaxRefreshAttempts.ShouldBe(12);
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_NullServicesAndKey_ThrowsForTheServices()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => WhiteListFlatFileHostingServiceCollectionExtensions.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh(null!, null!))
            .ParamName.ShouldBe("services");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_InvalidKey_ThrowsAndRegistersNothing(string? serviceKey)
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var exception = Should.Throw<ArgumentException>(() => services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh(serviceKey!));

        // Assert
        exception.ParamName.ShouldBe("serviceKey");
        services.ShouldBeEmpty();
    }

    [Fact]
    public void AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_InvalidOptionsOfTheKey_FailTheStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.MaxRetryDelay = TimeSpan.FromDays(2));
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.OptionsName.ShouldBe("tenant");
        exception.Message.ShouldContain("Invalid MF White List flat file daily refresh maximum retry delay: 2.00:00:00.");
    }

    [Fact]
    public async Task AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh_Key_SchedulesWithTheKeysOptionsAndRefresher()
    {
        // Arrange: 00:00 on 2019-11-21 in Warsaw; the default setup refreshes at 00:50, the key at 00:20 (both within the hour each wait
        // is capped at). The default setup gets a refresher of its own, so a service built with its options or refresher never reaches
        // the network.
        var clock = new TimerRecordingTimeProvider(new DateTimeOffset(2019, 11, 20, 23, 0, 0, TimeSpan.Zero));
        var refresher = new ScriptedRefresher();
        var defaultRefresher = new ScriptedRefresher();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.RefreshTime = new TimeSpan(0, 50, 0));
        services.AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh("tenant", options => options.RefreshTime = new TimeSpan(0, 20, 0));
        services.AddSingleton<IWhiteListFlatFileRefresher>(defaultRefresher);
        services.AddKeyedSingleton<IWhiteListFlatFileRefresher>("tenant", refresher);
        await using var provider = services.BuildServiceProvider();
        var service = provider.GetServices<IHostedService>().OfType<WhiteListFlatFileDailyRefreshService>().ElementAt(1);

        // Act
        await service.StartAsync(Token);
        var wait = await TakeAsync(clock.Timers, service);
        clock.Advance(wait);
        var call = await TakeAsync(refresher.Calls, service);
        await service.StopAsync(Token);

        // Assert
        wait.ShouldBe(TimeSpan.FromMinutes(20));
        call.Date.ShouldBe(Day);
        defaultRefresher.Calls.Count.ShouldBe(0);
    }
}
