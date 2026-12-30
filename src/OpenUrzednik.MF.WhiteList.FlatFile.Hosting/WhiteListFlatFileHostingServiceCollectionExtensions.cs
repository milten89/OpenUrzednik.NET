using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpenUrzednik.Extensions.Logging;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the daily refresh of the MF White List flat file (ADR-0027): a hosted service that brings each day into the hot store
/// after the ministry publishes it.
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
    /// Run one refresh per set of directories: two processes refreshing the same stores both download the day. Invalid options throw an
    /// <see cref="OptionsValidationException"/> when the host starts. Calling this method again only applies <paramref name="configure"/>;
    /// the service is registered once.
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
    /// Each key gets a hosted service of its own, which refreshes the key's stores; its options are named <paramref name="serviceKey"/>.
    /// Calling this method again with the same key only applies <paramref name="configure"/>.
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

        // A factory registration per setup: AddHostedService adds through TryAddEnumerable, which would keep only the first setup's.
        services.AddSingleton<IHostedService>(provider => new WhiteListFlatFileDailyRefreshService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            serviceKey,
            provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDailyRefreshOptions>>().Get(serviceKey),
            provider.GetService<TimeProvider>() ?? TimeProvider.System,
            // AddHttpClient, which the flat file's registration calls, registers logging, so the factory is always there.
            provider.GetRequiredService<ILoggerFactory>().CreateOpenUrzednikLogger<WhiteListFlatFileDailyRefreshService>()));
        return services;
    }
}
