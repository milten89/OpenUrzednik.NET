using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Extensions.Logging;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the daily refresh of the MF White List flat file (ADR-0027): a hosted service that brings each day into the hot store
/// after the ministry publishes it, and one that repairs the days the hot store reports as damaged.
/// </summary>
public static class WhiteListFlatFileHostingServiceCollectionExtensions
{
    /// <summary>
    /// Registers a hosted service that refreshes the flat file of <see cref="WhiteListFlatFileServiceCollectionExtensions.AddOpenUrzednikMFWhiteListFlatFile"/> once a day, with
    /// validated <see cref="WhiteListFlatFileDailyRefreshOptions"/>, and registers that flat file too when it isn't yet (with the default
    /// options).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each day's first attempt runs at <see cref="WhiteListFlatFileDailyRefreshOptions.RefreshTime"/> in Warsaw time, or as soon as the
    /// host starts when that time has passed (a day the hot store already has costs no download). A failed attempt is retried after
    /// <see cref="WhiteListFlatFileDailyRefreshOptions.RetryDelay"/>, doubled after each failure up to
    /// <see cref="WhiteListFlatFileDailyRefreshOptions.MaxRetryDelay"/>, at most
    /// <see cref="WhiteListFlatFileDailyRefreshOptions.MaxRefreshAttempts"/> times a day; then the service logs an error and waits for the
    /// next day. Each attempt resolves <see cref="IWhiteListFlatFileRefresher"/> in a scope of its own. A registered
    /// <see cref="TimeProvider"/> replaces the system clock.
    /// </para>
    /// <para>
    /// A returned error and a local file-system failure (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>) are logged
    /// and retried. Any other exception ends the service and the host handles it as
    /// <c>HostOptions.BackgroundServiceExceptionBehavior</c> says: by default the host stops. The service logs through the
    /// registered <see cref="ILoggerFactory"/> (category: <c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting.WhiteListFlatFileDailyRefreshService</c>;
    /// ids 2007–2010 of <see cref="WhiteListFlatFileLogEvents"/>).
    /// </para>
    /// <para>
    /// A second hosted service repairs the days the hot store reports as damaged (#554), when the store is an
    /// <see cref="IWhiteListFlatFileDamageSource"/>, as the default <see cref="WhiteListFlatFileDiskStore"/> is with
    /// <see cref="WhiteListFlatFileDamagedDay.Keep"/>: it replaces each day through <see cref="IWhiteListFlatFileRefresher.RepairAsync"/>,
    /// one at a time and never during the daily refresh. A failed repair is retried with the same delays and number of attempts as a failed
    /// refresh; then the service logs an error and forgets the day until the store reports it again. It treats exceptions as the daily
    /// refresh does, and logs in the category <c>OpenUrzednik.MF.WhiteList.FlatFile.Hosting.WhiteListFlatFileRepairService</c> (ids
    /// 2012–2016).
    /// </para>
    /// <para>
    /// Run one refresh per set of directories: two processes refreshing the same stores both download the day. Invalid options throw an
    /// <see cref="OptionsValidationException"/> when the host starts. Calling this method again only applies <paramref name="configure"/>;
    /// each service is registered once.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddOpenUrzednikMFWhiteListFlatFileDailyRefresh(this IServiceCollection services,
        Action<WhiteListFlatFileDailyRefreshOptions>? configure = null)
    {
        // Stryker disable once Statement : equivalent, AddOptions throws the same ArgumentNullException for services before anything is registered (as in the flat-file DI package)
        ArgumentNullException.ThrowIfNull(services);

        return Add(services, serviceKey: null, configure);
    }

    /// <summary>
    /// Registers a hosted service that refreshes the flat file of <see cref="WhiteListFlatFileServiceCollectionExtensions.AddKeyedOpenUrzednikMFWhiteListFlatFile"/> with the same
    /// <paramref name="serviceKey"/> once a day, with its own validated <see cref="WhiteListFlatFileDailyRefreshOptions"/>, and registers
    /// that flat file too when it isn't yet (with the default options). Everything else works as in
    /// <see cref="AddOpenUrzednikMFWhiteListFlatFileDailyRefresh"/>.
    /// </summary>
    /// <remarks>
    /// Each key gets hosted services of its own, which refresh the key's stores and repair its damaged days; their options are named
    /// <paramref name="serviceKey"/>. Calling this method again with the same key only applies <paramref name="configure"/>.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceKey">The key of the flat-file setup to refresh; also the name of the options.</param>
    /// <param name="configure">Sets the options of this key; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="serviceKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="serviceKey"/> is empty or white space.</exception>
    public static IServiceCollection AddKeyedOpenUrzednikMFWhiteListFlatFileDailyRefresh(this IServiceCollection services, string serviceKey,
        Action<WhiteListFlatFileDailyRefreshOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        return Add(services, serviceKey, configure);
    }

    private static IServiceCollection Add(IServiceCollection services, string? serviceKey, Action<WhiteListFlatFileDailyRefreshOptions>? configure)
    {
        // A null name is the default options' name.
        var options = services.AddOptions<WhiteListFlatFileDailyRefreshOptions>(serviceKey);
        if (configure is not null)
            options.Configure(configure);

        if (WhiteListFlatFileDailyRefreshRegistration.IsRegistered(services, serviceKey))
            return services;

        // The flat file the service refreshes; a setup already registered keeps its options and stores.
        if (serviceKey is null)
            services.AddOpenUrzednikMFWhiteListFlatFile();
        else
            services.AddKeyedOpenUrzednikMFWhiteListFlatFile(serviceKey);

        services.AddSingleton(new WhiteListFlatFileDailyRefreshRegistration(serviceKey));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WhiteListFlatFileDailyRefreshOptions>, WhiteListFlatFileDailyRefreshOptionsValidation>());
        options.ValidateOnStart();

        // A null key registers it without one. The repair starts first, so it hears of a damage that the daily refresh's first attempt finds.
        services.AddKeyedSingleton(serviceKey, (provider, _) => new WhiteListFlatFileSetupRefresher(
            provider.GetRequiredService<IServiceScopeFactory>(), serviceKey));
        AddHostedService(services, serviceKey, static (refresher, settings, timeProvider, logger)
            => new WhiteListFlatFileRepairService(refresher, settings, timeProvider, logger));
        AddHostedService(services, serviceKey, static (refresher, settings, timeProvider, logger)
            => new WhiteListFlatFileDailyRefreshService(refresher, settings, timeProvider, logger));
        return services;
    }

    // A factory registration per setup: AddHostedService<T> adds through TryAddEnumerable, which would keep only the first setup's.
    private static void AddHostedService<TService>(IServiceCollection services, string? serviceKey,
        Func<WhiteListFlatFileSetupRefresher, WhiteListFlatFileDailyRefreshOptions, TimeProvider, IOpenUrzednikLogger, TService> create)
        where TService : class, IHostedService
        => services.AddSingleton<IHostedService>(provider => create(
            // A null key is the registration without one (above), so no branch for it: its mutant would be equivalent (ADR-0028).
            provider.GetRequiredKeyedService<WhiteListFlatFileSetupRefresher>(serviceKey),
            provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDailyRefreshOptions>>().Get(serviceKey),
            provider.GetService<TimeProvider>() ?? TimeProvider.System,
            // AddHttpClient, which the flat file's registration calls, registers logging, so the factory is always there.
            provider.GetRequiredService<ILoggerFactory>().CreateOpenUrzednikLogger<TService>()));
}
