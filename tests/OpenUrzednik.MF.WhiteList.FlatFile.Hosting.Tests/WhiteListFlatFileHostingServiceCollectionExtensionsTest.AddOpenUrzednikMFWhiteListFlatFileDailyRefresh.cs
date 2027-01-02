using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Dates;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting.Tests;

public sealed partial class WhiteListFlatFileHostingServiceCollectionExtensionsTest
{
    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_Default_RegistersTheRepairAndTheRefreshAndTheFlatFile()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var returned = services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();

        // Assert
        returned.ShouldBeSameAs(services);
        using var provider = services.BuildServiceProvider();
        SingleDailyRefresh(provider);
        provider.GetRequiredService<IWhiteListFlatFileRefresher>().ShouldBeOfType<WhiteListFlatFileRefresher>();
        provider.GetRequiredService<IWhiteListFlatFileVerifier>().ShouldNotBeNull();
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_CalledTwice_RegistersTheServicesOnceAndAppliesBothConfigurations()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.MaxRefreshAttempts = 3);
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.RefreshTime = TimeSpan.FromHours(1));

        // Assert
        using var provider = services.BuildServiceProvider();
        SingleDailyRefresh(provider);
        var options = provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDailyRefreshOptions>>().Get(Options.DefaultName);
        options.MaxRefreshAttempts.ShouldBe(3);
        options.RefreshTime.ShouldBe(TimeSpan.FromHours(1));
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_FlatFileRegisteredBefore_KeepsItsOptions()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.MaxStoreDays = 3);

        // Act
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileOptions>>().Get(Options.DefaultName).MaxStoreDays.ShouldBe(3);
        provider.GetServices<IWhiteListFlatFileVerifier>().ShouldHaveSingleItem();
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_NullServices_Throws()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => WhiteListFlatFileHostingServiceCollectionExtensions.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(null!))
            .ParamName.ShouldBe("services");
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_InvalidOptions_FailTheStartupValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.MaxRefreshAttempts = 0);
        using var provider = services.BuildServiceProvider();

        // Act
        var exception = Should.Throw<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        exception.Message.ShouldContain("Invalid MF White List flat file daily refresh attempts: 0.");
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_Host_RefreshesWhenTheHostStarts()
    {
        // Arrange
        var refresher = new ScriptedRefresher();
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddSingleton<TimeProvider>(new TimerRecordingTimeProvider(Noon));
        builder.Services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
        builder.Services.AddSingleton<IWhiteListFlatFileRefresher>(refresher);
        using var host = builder.Build();

        // Act
        await host.StartAsync(Token);
        var call = await TakeAsync(refresher.Calls, SingleDailyRefresh(host.Services));
        await host.StopAsync(Token);

        // Assert
        call.Date.ShouldBe(Day);
        call.CancellationToken.IsCancellationRequested.ShouldBeTrue();
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_HostWithInvalidOptions_FailsToStart()
    {
        // Arrange
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.RetryDelay = TimeSpan.Zero);
        using var host = builder.Build();

        // Act
        var exception = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(Token));

        // Assert
        exception.Message.ShouldContain("Invalid MF White List flat file daily refresh retry delay: 00:00:00.");
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_NoTimeProvider_SchedulesOnTheSystemClock()
    {
        // Arrange: a refresh time of 00:00 has always passed, so the first attempt runs at once.
        var refresher = new ScriptedRefresher();
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options => options.RefreshTime = TimeSpan.Zero);
        services.AddSingleton<IWhiteListFlatFileRefresher>(refresher);
        await using var provider = services.BuildServiceProvider();
        var service = SingleDailyRefresh(provider);
        var before = WarsawCalendar.Today(TimeProvider.System).ToPublicDate();

        // Act
        await service.StartAsync(Token);
        var call = await TakeAsync(refresher.Calls, service);
        var after = WarsawCalendar.Today(TimeProvider.System).ToPublicDate();
        await service.StopAsync(Token);

        // Assert: one of the two, should the test run across midnight in Warsaw.
        call.Date.ShouldBeOneOf(before, after);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_RealFlatFile_RefreshesEachDayAndRetriesADayNotPublished()
    {
        // Arrange: the fixture's day is published, the next one isn't; refresh at 06:00 and retry after 2 minutes.
        var clock = new TimerRecordingTimeProvider(Noon);
        using var logging = new SignallingLoggerProvider();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddLogging(builder => builder.AddProvider(logging));
        OnTestFolders(services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = _root.File("work")));
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(options =>
        {
            options.RefreshTime = new TimeSpan(6, 0, 0);
            options.RetryDelay = TimeSpan.FromMinutes(2);
        });
        await using var provider = services.BuildServiceProvider();
        var service = SingleDailyRefresh(provider);
        var verifier = provider.GetRequiredService<IWhiteListFlatFileVerifier>();

        // Act: 12:00 on 2019-11-21, then 06:00 on 2019-11-22, 18 hourly timers later. The clock moves only once the service waits on
        // each timer: moved between the service's reading of the clock and its timer, it would leave that timer unfired.
        await service.StartAsync(Token);
        var firstDay = await TakeAsync(logging.Entries, service);
        for (var hour = 0; hour < 18; hour++)
        {
            while (await TakeAsync(clock.Timers, service) != TimeSpan.FromHours(1))
            {
                // The download's own timers (its 30-minute deadline) come before the service's first one.
            }

            clock.Advance(TimeSpan.FromHours(1));
        }

        var secondDay = await TakeAsync(logging.Entries, service);
        var published = await verifier.CheckNipBankAccountAsync(Nip, Account, Day, Token);
        var notPublished = await verifier.CheckNipBankAccountAsync(Nip, Account, Day.AddDays(1), Token);
        await service.StopAsync(Token);

        // Assert
        firstDay.Level.ShouldBe(LogLevel.Information);
        firstDay.EventId.ShouldBe(new EventId(WhiteListFlatFileLogEvents.RefreshSucceeded, nameof(WhiteListFlatFileLogEvents.RefreshSucceeded)));
        firstDay.Message.ShouldContain("2019-11-21");
        firstDay.Message.ShouldContain("download");
        secondDay.Level.ShouldBe(LogLevel.Warning);
        secondDay.EventId.Id.ShouldBe(WhiteListFlatFileLogEvents.RefreshAttemptFailed);
        secondDay.Message.ShouldContain("2019-11-22");
        secondDay.Message.ShouldContain(NotFoundError.ErrorCode);
        secondDay.Message.ShouldContain("2019-11-22T05:02:00Z");
        published.Value.VatStatus.ShouldBe(VatStatus.Exempt);
        notPublished.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_DailyRefreshInProgress_HoldsTheRegisteredSetupRefresher()
    {
        // Arrange
        var refresher = new ScriptedRefresher();
        await using var provider = BuildScripted(refresher, new DamageReportingStore());
        var setup = provider.GetRequiredService<WhiteListFlatFileSetupRefresher>();
        var service = SingleDailyRefresh(provider);
        await service.StartAsync(Token);
        var refreshCall = await TakeAsync(refresher.Calls, service);

        // Act: a repair through the setup's refresher reaches the scripted one before RunAsync returns, unless the refresh holds the gate.
        var repair = setup.RunAsync(SetupCalls.Repair, DateOnly.FromDateTime(Day), Token);
        var repairsDuringTheRefresh = refresher.Repairs.Count;
        refreshCall.Succeed();
        var repairCall = await ServiceSteps.TakeAsync(refresher.Repairs, repair);
        repairCall.Succeed();
        await repair;
        await service.StopAsync(Token);

        // Assert
        repairsDuringTheRefresh.ShouldBe(0);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_RepairInProgress_HoldsTheRegisteredSetupRefresher()
    {
        // Arrange
        var refresher = new ScriptedRefresher();
        var store = new DamageReportingStore();
        await using var provider = BuildScripted(refresher, store);
        var setup = provider.GetRequiredService<WhiteListFlatFileSetupRefresher>();
        var service = RepairOf(provider);
        await service.StartAsync(Token);
        store.Report(Day.AddDays(-1));
        var repairCall = await TakeAsync(refresher.Repairs, service);

        // Act: as above, a refresh while the repair holds the gate.
        var refresh = setup.RunAsync(SetupCalls.Refresh, DateOnly.FromDateTime(Day), Token);
        var refreshesDuringTheRepair = refresher.Calls.Count;
        repairCall.Succeed();
        var refreshCall = await ServiceSteps.TakeAsync(refresher.Calls, refresh);
        refreshCall.Succeed();
        await refresh;
        await service.StopAsync(Token);

        // Assert
        refreshesDuringTheRepair.ShouldBe(0);
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileDailyRefresh_RealFlatFileWithADamagedDay_RepairsItFromTheArchive()
    {
        // Arrange: a refreshed day, then one changed byte in its stored file, which the verifier's next lookup finds.
        using var logging = new SignallingLoggerProvider("WhiteListFlatFileRepairService");
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new TimerRecordingTimeProvider(Noon));
        services.AddLogging(builder => builder.AddProvider(logging));
        OnTestFolders(services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = _root.File("work")));
        services.AddOpenUrzednikMFWhiteListFlatFileDailyRefresh();
        await using var provider = services.BuildServiceProvider();
        var refreshed = await provider.GetRequiredService<IWhiteListFlatFileRefresher>().RefreshAsync(Day, Token);
        refreshed.IsSuccess.ShouldBeTrue();
        DamageTheHotDay();
        var verifier = provider.GetRequiredService<IWhiteListFlatFileVerifier>();
        var service = RepairOf(provider);
        await service.StartAsync(Token);

        // Act
        var damaged = await verifier.CheckNipBankAccountAsync(Nip, Account, Day, Token);
        var entry = await TakeAsync(logging.Entries, service);
        var repaired = await verifier.CheckNipBankAccountAsync(Nip, Account, Day, Token);
        await service.StopAsync(Token);

        // Assert
        damaged.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<IntegrityCheckFailedError>();
        entry.EventId.ShouldBe(new EventId(WhiteListFlatFileLogEvents.RepairSucceeded, nameof(WhiteListFlatFileLogEvents.RepairSucceeded)));
        entry.Message.ShouldContain("2019-11-21");
        entry.Message.ShouldContain("from archive");
        repaired.Value.VatStatus.ShouldBe(VatStatus.Exempt);
    }
}
