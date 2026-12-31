using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using OpenUrzednik.Http.DependencyInjection;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the MF White List flat file (ADR-0027) in a service collection: the verifier, the download client, the refresher and the
/// stores, and replaces either store, the archive format or the retention policy.
/// </summary>
public static class WhiteListFlatFileServiceCollectionExtensions
{
    /// <summary>
    /// The name of the <see cref="HttpClient"/> of <see cref="AddOpenUrzednikMFWhiteListFlatFile"/>, and the prefix of each key's client
    /// name (<see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>).
    /// </summary>
    public const string HttpClientName = "OpenUrzednik.MF.WhiteList.FlatFile";

    /// <summary>
    /// Registers the flat file with validated <see cref="WhiteListFlatFileOptions"/>: <see cref="IWhiteListFlatFileVerifier"/> and
    /// <see cref="WhiteListFlatFileVerifier"/> (one per app), <see cref="WhiteListFlatFileDownloadClient"/> on one named
    /// <see cref="HttpClient"/>, <see cref="IWhiteListFlatFileRefresher"/> and <see cref="WhiteListFlatFileRefresher"/>, and the
    /// built-in disk stores as <see cref="IWhiteListFlatFileStore"/> (the hot store, a <see cref="WhiteListFlatFileDiskStore"/>) and
    /// <see cref="IWhiteListFlatFileArchiveStore"/> (the cold cache, a <see cref="WhiteListFlatFileDiskArchiveStore"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stores and the verifier are singletons, so the verifier checks the days the refresher imports into the same hot store; the
    /// download client and the refresher are transient, as clients of <c>IHttpClientFactory</c> are. The refresher gets the binary
    /// archive format and the default retention policy (<see cref="WhiteListFlatFileOptions.MaxStoreDays"/>), and no ministry archive
    /// store, unless the <c>Use…</c> methods of the returned builder register them. The hot disk store reads its day files with the
    /// read method of <see cref="WhiteListFlatFileOptions.Profile"/> unless its own options set one
    /// (<see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/>, through <see cref="UseOpenUrzednikMFWhiteListFlatFileStore{TStore, TOptions}"/>).
    /// </para>
    /// <para>
    /// The components log through the registered <see cref="ILoggerFactory"/> (category: the component's full type name), trace on the
    /// <c>ActivitySource</c> named <see cref="WhiteListFlatFileTelemetry.SourceName"/> and record on the container's meter of that name.
    /// A registered <see cref="TimeProvider"/> replaces the default. The <see cref="HttpClient.Timeout"/> of the named client is
    /// <see cref="WhiteListFlatFileOptions.Timeout"/>, or 30 minutes when it isn't set, so it doesn't cut the download short.
    /// </para>
    /// <para>
    /// No resilience is added. A resilience handler chained on the returned builder needs total and attempt timeouts above
    /// <see cref="WhiteListFlatFileOptions.Timeout"/>; its rejections (timeout, open circuit breaker, rate limiter) are returned as
    /// <c>RequestTimeoutError</c> and <c>ServiceUnavailableError</c> (without a status code), not thrown. A client you register yourself
    /// gets the same translation from <see cref="AddOpenUrzednikMFWhiteListFlatFileRejectionHandler"/>.
    /// </para>
    /// <para>
    /// Invalid options (the flat file's and the disk stores') throw an <see cref="OptionsValidationException"/> at startup (or when a
    /// component is first created, without a host). Calling this method again only applies <paramref name="configure"/>; the services are
    /// registered once.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options, e.g. <see cref="WhiteListFlatFileOptions.Profile"/>; <see langword="null"/> keeps the
    /// defaults.</param>
    /// <returns>The builder of the download client's <see cref="HttpClient"/>, for the <c>Use…</c> methods, a resilience handler or other
    /// configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IHttpClientBuilder AddOpenUrzednikMFWhiteListFlatFile(this IServiceCollection services, Action<WhiteListFlatFileOptions>? configure = null)
    {
        // Stryker disable once Statement : equivalent, AddOptions throws the same ArgumentNullException for services before anything is registered (checked by hand with Microsoft.Extensions 10)
        ArgumentNullException.ThrowIfNull(services);

        return Add(services, HttpClientName, serviceKey: null, configure);
    }

    /// <summary>
    /// Registers the flat file as keyed services under <paramref name="serviceKey"/>, with their own named <see cref="HttpClient"/>,
    /// validated <see cref="WhiteListFlatFileOptions"/> and stores, so an app can keep several flat-file setups (e.g. one per tenant's
    /// directories). It registers the same services as <see cref="AddOpenUrzednikMFWhiteListFlatFile"/>, each under the key.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Inject a service with <c>[FromKeyedServices("key")] IWhiteListFlatFileVerifier verifier</c>, or resolve it with
    /// <c>GetRequiredKeyedService&lt;IWhiteListFlatFileVerifier&gt;("key")</c>. The app's container must support keyed services, as
    /// Microsoft's dependency injection 8.0 and later does.
    /// </para>
    /// <para>
    /// Each key has its own <see cref="HttpClient"/>, named <see cref="HttpClientName"/> + <c>":"</c> + <paramref name="serviceKey"/>,
    /// its own options, named <paramref name="serviceKey"/>, and its own stores. Give each key directories of its own: two setups on the
    /// default directories share the stored days, and each one's limits trim the other's. Everything else works as in
    /// <see cref="AddOpenUrzednikMFWhiteListFlatFile"/>, which can be used alongside. Calling this method again with the same key only
    /// applies <paramref name="configure"/>.
    /// </para>
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceKey">The key the services are registered under; also the name of their options.</param>
    /// <param name="configure">Sets the options of this key; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The builder of this key's <see cref="HttpClient"/>, for the <c>Use…</c> methods, a resilience handler or other
    /// configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="serviceKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="serviceKey"/> is empty or white space.</exception>
    public static IHttpClientBuilder AddKeyedOpenUrzednikMFWhiteListFlatFile(this IServiceCollection services, string serviceKey,
        Action<WhiteListFlatFileOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        return Add(services, HttpClientName + ":" + serviceKey, serviceKey, configure);
    }

    /// <summary>
    /// Makes a flat-file download client registered without <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> return a resilience handler's
    /// rejections as errors: a timeout as a <c>RequestTimeoutError</c>, an open circuit breaker or a rate limiter as a
    /// <c>ServiceUnavailableError</c> (without a status code), instead of a thrown exception.
    /// </summary>
    /// <remarks>
    /// The handler goes first in the chain, outside every resilience handler, wherever that one is added (on this builder, before, or
    /// through <c>ConfigureHttpClientDefaults</c>). Calling this method again, or on the builder
    /// <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> returns, adds nothing: that builder already has it.
    /// </remarks>
    /// <param name="builder">The builder of the <see cref="HttpClient"/> the download client uses.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static IHttpClientBuilder AddOpenUrzednikMFWhiteListFlatFileRejectionHandler(this IHttpClientBuilder builder)
    {
        // Stryker disable once Statement : equivalent, ConfigureAdditionalHttpMessageHandlers throws the same ArgumentNullException for builder (checked by hand with Microsoft.Extensions 10)
        ArgumentNullException.ThrowIfNull(builder);

        // Inserted first rather than appended, so it stays outside every resilience handler: one chained on the builder later,
        // one added before this call, and one from ConfigureHttpClientDefaults, whose handlers come before the named client's.
        return builder.ConfigureAdditionalHttpMessageHandlers(static (handlers, _) =>
        {
            // Already in the list means an earlier call inserted it at 0; only an app inserting its own handler at 0 in between could
            // move it inward, which a handler meant to sit outside resilience doesn't do.
            foreach (var handler in handlers)
            {
                if (handler is ResilienceRejectionHandler)
                    return;
            }

            handlers.Insert(0, new ResilienceRejectionHandler());
        });
    }

    /// <summary>
    /// Replaces the hot store (the <see cref="IWhiteListFlatFileStore"/> the verifier checks and the refresher imports into) with a
    /// <typeparamref name="TStore"/> built with its own <typeparamref name="TOptions"/>, e.g. a store package's, or sets the options of
    /// the built-in <see cref="WhiteListFlatFileDiskStore"/> (<c>UseOpenUrzednikMFWhiteListFlatFileStore&lt;WhiteListFlatFileDiskStore,
    /// WhiteListFlatFileDiskStoreOptions&gt;(options =&gt; options.Directory = …)</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The store is a singleton of the setup, created when it is first needed: <c>ActivatorUtilities</c> calls its longest public
    /// constructor whose parameters it can fill, with the options and the container's services (a <see cref="TimeProvider"/>, an
    /// <c>ILogger&lt;TStore&gt;</c>); so its constructor must take a <typeparamref name="TOptions"/>, or resolving the store throws an
    /// <see cref="InvalidOperationException"/>. The built-in disk store is built by the package instead, with its logger and the
    /// profile's read method when its options set none. The container disposes the store.
    /// </para>
    /// <para>
    /// The options are named per setup and role, so a keyed setup's store has its own. They are set only through
    /// <paramref name="configure"/>; the built-in disk store's options are validated at startup. Calling a <c>Use…Store</c> method again
    /// replaces the store again; each call's <paramref name="configure"/> still applies to its options type.
    /// </para>
    /// </remarks>
    /// <typeparam name="TStore">The hot store's type.</typeparam>
    /// <typeparam name="TOptions">The store's options type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <param name="configure">Sets the store's options; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileStore<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder builder, Action<TOptions>? configure = null)
        where TStore : class, IWhiteListFlatFileStore
        where TOptions : class
    {
        var setup = FindSetup(builder);
        var optionsName = setup.StoreOptionsName;
        Configure(builder.Services, optionsName, configure);
        setup.CreateStore = typeof(TStore) == typeof(WhiteListFlatFileDiskStore) && typeof(TOptions) == typeof(WhiteListFlatFileDiskStoreOptions)
            ? setup.CreateDiskStore
            : provider => Activate<TStore, TOptions>(provider, optionsName);
        return builder;
    }

    /// <summary>
    /// Replaces the hot store (the <see cref="IWhiteListFlatFileStore"/> the verifier checks and the refresher imports into) with a
    /// <typeparamref name="TStore"/> without options, e.g. <see cref="WhiteListFlatFileMemoryStore"/>.
    /// </summary>
    /// <remarks>
    /// The store is a singleton of the setup, created when it is first needed: <c>ActivatorUtilities</c> calls its longest public
    /// constructor whose parameters the container's services can fill. <see cref="WhiteListFlatFileDiskStore"/> brings back the built-in
    /// disk store, with the options its other <c>Use…Store</c> call set. The container disposes the store.
    /// </remarks>
    /// <typeparam name="TStore">The hot store's type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileStore<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>(this IHttpClientBuilder builder)
        where TStore : class, IWhiteListFlatFileStore
    {
        var setup = FindSetup(builder);
        setup.CreateStore = typeof(TStore) == typeof(WhiteListFlatFileDiskStore)
            ? setup.CreateDiskStore
            : static provider => ActivatorUtilities.CreateInstance<TStore>(provider);
        return builder;
    }

    /// <summary>
    /// Replaces the cold cache (the refresher's <see cref="IWhiteListFlatFileArchiveStore"/>, which keeps an archive of each day for
    /// restores) with a <typeparamref name="TStore"/> built with its own <typeparamref name="TOptions"/>, or sets the options of the
    /// built-in <see cref="WhiteListFlatFileDiskArchiveStore"/>.
    /// </summary>
    /// <remarks>
    /// The store is a singleton of the setup, created when it is first needed: <c>ActivatorUtilities</c> calls its longest public
    /// constructor whose parameters it can fill, with the options and the container's services; so its constructor must take a
    /// <typeparamref name="TOptions"/>, or resolving the store throws an <see cref="InvalidOperationException"/>. The options are named
    /// per setup and role, and set only through <paramref name="configure"/>; the built-in store's are validated at startup. The
    /// container disposes the store. Calling this method again replaces the store again.
    /// </remarks>
    /// <typeparam name="TStore">The cold cache's type.</typeparam>
    /// <typeparam name="TOptions">The store's options type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <param name="configure">Sets the store's options; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileArchiveStore<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder builder, Action<TOptions>? configure = null)
        where TStore : class, IWhiteListFlatFileArchiveStore
        where TOptions : class
    {
        var setup = FindSetup(builder);
        var optionsName = setup.ArchiveStoreOptionsName;
        Configure(builder.Services, optionsName, configure);
        setup.CreateArchiveStore = provider => Activate<TStore, TOptions>(provider, optionsName);
        return builder;
    }

    /// <summary>
    /// Gives the refresher a ministry archive store, a second <see cref="IWhiteListFlatFileArchiveStore"/> that keeps the ministry's
    /// original <c>.7z</c> of each downloaded day, unchanged, up to <see cref="WhiteListFlatFileOptions.MaxMinistryArchiveDays"/>
    /// (ADR-0027); without this call the refresher keeps none. Restores read the cold cache; the refresher reads this store only for a
    /// day whose archive in the cold cache fails its check and that neither a download nor its previous archive restores (#628), and
    /// restoring from an original doesn't write it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The store is a singleton of the setup, created when the refresher first needs it: <c>ActivatorUtilities</c> calls its longest
    /// public constructor whose parameters it can fill, with the options and the container's services; so its constructor must take a
    /// <typeparamref name="TOptions"/>, or resolving the refresher throws an <see cref="InvalidOperationException"/>. The container
    /// disposes the store. It isn't registered as a service of its own.
    /// </para>
    /// <para>
    /// For the built-in <see cref="WhiteListFlatFileDiskArchiveStore"/>, a <see cref="WhiteListFlatFileDiskArchiveStoreOptions.Directory"/>
    /// left unset is an <c>originals</c> folder next to the default cold cache (<c>OpenUrzednik/MF.WhiteList.FlatFile/originals</c> under
    /// the local application data): the refresher rejects two disk archive stores of one directory. Its options are validated at startup.
    /// Calling this method again replaces the store again.
    /// </para>
    /// </remarks>
    /// <typeparam name="TStore">The ministry archive store's type.</typeparam>
    /// <typeparam name="TOptions">The store's options type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <param name="configure">Sets the store's options; <see langword="null"/> keeps the defaults.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileMinistryArchiveStore<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder builder, Action<TOptions>? configure = null)
        where TStore : class, IWhiteListFlatFileArchiveStore
        where TOptions : class
    {
        var setup = FindSetup(builder);
        var optionsName = setup.MinistryArchiveStoreOptionsName;
        Configure(builder.Services, optionsName, configure);
        builder.Services.AddKeyedSingleton<IWhiteListFlatFileArchiveStore>(setup.RoleKey(WhiteListFlatFileSetup.MinistryArchiveStoreRole),
            (provider, _) => Activate<TStore, TOptions>(provider, optionsName));
        setup.Register(WhiteListFlatFileSetup.MinistryArchiveStoreRole);
        return builder;
    }

    /// <summary>
    /// Replaces the archive format the cold cache keeps (by default <see cref="WhiteListFlatFileBinaryArchiveFormat"/>) with a
    /// <typeparamref name="TFormat"/>, e.g. <see cref="WhiteListFlatFileMinistryArchiveFormat"/>, the ministry's <c>.7z</c>.
    /// </summary>
    /// <remarks>
    /// The format is a singleton of the setup, created when the refresher first needs it: <c>ActivatorUtilities</c> calls its longest
    /// public constructor whose parameters the container's services can fill. The container disposes it. Calling this method again
    /// replaces the format again.
    /// </remarks>
    /// <typeparam name="TFormat">The archive format's type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileArchiveFormat<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TFormat>(this IHttpClientBuilder builder)
        where TFormat : class, IWhiteListFlatFileArchiveFormat
    {
        var setup = FindSetup(builder);
        builder.Services.AddKeyedSingleton<IWhiteListFlatFileArchiveFormat>(setup.RoleKey(WhiteListFlatFileSetup.ArchiveFormatRole),
            static (provider, _) => ActivatorUtilities.CreateInstance<TFormat>(provider));
        setup.Register(WhiteListFlatFileSetup.ArchiveFormatRole);
        return builder;
    }

    /// <summary>
    /// Replaces the retention policy that chooses the hot store's days to delete after each refresh and restore (by default a
    /// <see cref="WhiteListFlatFileNewestDaysRetentionPolicy"/> of <see cref="WhiteListFlatFileOptions.MaxStoreDays"/>) with a
    /// <typeparamref name="TPolicy"/>.
    /// </summary>
    /// <remarks>
    /// The policy is a singleton of the setup, created when the refresher first needs it: <c>ActivatorUtilities</c> calls its longest
    /// public constructor whose parameters the container's services can fill (a <see cref="TimeProvider"/>, its own options through
    /// <c>IOptions&lt;T&gt;</c>). The container disposes it. Calling this method again replaces the policy again.
    /// </remarks>
    /// <typeparam name="TPolicy">The retention policy's type.</typeparam>
    /// <param name="builder">The builder <see cref="AddOpenUrzednikMFWhiteListFlatFile"/> or <see cref="AddKeyedOpenUrzednikMFWhiteListFlatFile"/>
    /// returned.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="builder"/> isn't one of a flat-file registration.</exception>
    public static IHttpClientBuilder UseOpenUrzednikMFWhiteListFlatFileRetentionPolicy<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TPolicy>(this IHttpClientBuilder builder)
        where TPolicy : class, IWhiteListFlatFileRetentionPolicy
    {
        var setup = FindSetup(builder);
        builder.Services.AddKeyedSingleton<IWhiteListFlatFileRetentionPolicy>(setup.RoleKey(WhiteListFlatFileSetup.RetentionPolicyRole),
            static (provider, _) => ActivatorUtilities.CreateInstance<TPolicy>(provider));
        setup.Register(WhiteListFlatFileSetup.RetentionPolicyRole);
        return builder;
    }

    /// <summary>
    /// The download client's <see cref="HttpClient.Timeout"/>: <see cref="WhiteListFlatFileOptions.Timeout"/>, which covers the whole
    /// download, or its default of 30 minutes, so the client's own deadline never cuts the download short.
    /// </summary>
    internal static TimeSpan HttpClientTimeout(WhiteListFlatFileOptions options)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var timeout = options.Timeout;
        return timeout.HasValue ? timeout.GetValueOrDefault() : TimeSpan.FromMinutes(30);
    }

    private static IHttpClientBuilder Add(IServiceCollection services, string name, string? serviceKey, Action<WhiteListFlatFileOptions>? configure)
    {
        // A null name is the default options' name.
        var options = services.AddOptions<WhiteListFlatFileOptions>(serviceKey);
        if (configure is not null)
            options.Configure(configure);

        if (WhiteListFlatFileSetup.Find(services, name) is not null)
            return services.AddHttpClient(name);

        var setup = new WhiteListFlatFileSetup(name, serviceKey);
        services.AddSingleton(setup);
        options.ValidateOnStart();
        AddStoreOptions(services, setup);
        AddServices(services, setup);
        return services.AddHttpClient(name).AddOpenUrzednikMFWhiteListFlatFileRejectionHandler()
            .ConfigureHttpClient((provider, httpClient) => httpClient.Timeout = HttpClientTimeout(setup.GetOptions(provider)));
    }

    // The options of the built-in stores in each role, validated at startup: the hot store's read method follows the profile, and the
    // ministry archive store's directory defaults to a folder of its own.
    private static void AddStoreOptions(IServiceCollection services, WhiteListFlatFileSetup setup)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WhiteListFlatFileOptions>, WhiteListFlatFileOptionsValidation>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WhiteListFlatFileDiskStoreOptions>, WhiteListFlatFileDiskStoreOptionsValidation>());
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<WhiteListFlatFileDiskArchiveStoreOptions>, WhiteListFlatFileDiskArchiveStoreOptionsValidation>());

        services.AddOptions<WhiteListFlatFileDiskStoreOptions>(setup.StoreOptionsName)
            .PostConfigure<IServiceProvider>((options, provider) => ApplyProfile(options, setup, provider))
            .ValidateOnStart();
        services.AddOptions<WhiteListFlatFileDiskArchiveStoreOptions>(setup.ArchiveStoreOptionsName).ValidateOnStart();
        services.AddOptions<WhiteListFlatFileDiskArchiveStoreOptions>(setup.MinistryArchiveStoreOptionsName)
            .PostConfigure(static options => options.Directory ??= WhiteListFlatFileSetup.MinistryArchiveDirectory(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify)))
            .ValidateOnStart();
    }

    // The profile's read method, unless the options set one. Invalid flat-file options leave the read method alone: their own
    // validation reports them (at startup, or when a component that takes them is created), and a second report here would only
    // repeat it, turning the startup's one OptionsValidationException into an AggregateException of two.
    private static void ApplyProfile(WhiteListFlatFileDiskStoreOptions options, WhiteListFlatFileSetup setup, IServiceProvider provider)
    {
        try
        {
            options.ReadMethod = ProfileDefaults.ReadMethod(setup.GetOptions(provider), options);
        }
        catch (OptionsValidationException)
        {
            // Reported by the flat-file options' validation; see above.
        }
    }

    // The setup's services: without a key in the default setup (a null key registers a service without one), else under the key.
    private static void AddServices(IServiceCollection services, WhiteListFlatFileSetup setup)
    {
        var key = setup.ServiceKey;
        services.TryAddSingleton(static provider => new WhiteListFlatFileContainerTelemetry.ContainerMetrics(provider));

        // Resolved once per container, like the default IOptions<T>: a later configuration reload isn't picked up. A null name is the
        // default options' name.
        services.AddKeyedSingleton(key, (provider, _) => new WhiteListFlatFileSetup.SetupOptions(
            provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileOptions>>().Get(key)));
        services.AddKeyedSingleton(key, (provider, _) => setup.CreateStore(provider));
        services.AddKeyedSingleton(key, (provider, _) => setup.CreateArchiveStore(provider));
        services.AddKeyedSingleton(key, (provider, _) => new WhiteListFlatFileVerifier(setup.Get<IWhiteListFlatFileStore>(provider),
            setup.GetOptions(provider), provider.GetService<TimeProvider>(), WhiteListFlatFileContainerTelemetry.Full<WhiteListFlatFileVerifier>(provider)));
        services.TryAddKeyedSingleton<IWhiteListFlatFileVerifier>(key, (provider, _) => setup.Get<WhiteListFlatFileVerifier>(provider));

#pragma warning disable IDISP004 // A client from IHttpClientFactory needs no disposal: the factory owns its handlers.
        services.AddKeyedTransient(key, (provider, _) => new WhiteListFlatFileDownloadClient(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(setup.Name), setup.GetOptions(provider), provider.GetService<TimeProvider>(),
            WhiteListFlatFileContainerTelemetry.Full<WhiteListFlatFileDownloadClient>(provider)));
#pragma warning restore IDISP004
        services.AddKeyedTransient(key, (provider, _) => CreateRefresher(provider, setup));
        services.TryAddKeyedTransient<IWhiteListFlatFileRefresher>(key, (provider, _) => setup.Get<WhiteListFlatFileRefresher>(provider));
    }

    private static WhiteListFlatFileRefresher CreateRefresher(IServiceProvider provider, WhiteListFlatFileSetup setup)
        => new(setup.Get<WhiteListFlatFileDownloadClient>(provider), setup.Get<IWhiteListFlatFileStore>(provider),
            setup.Get<IWhiteListFlatFileArchiveStore>(provider),
            setup.GetOptional<IWhiteListFlatFileArchiveFormat>(provider, WhiteListFlatFileSetup.ArchiveFormatRole),
            setup.GetOptional<IWhiteListFlatFileRetentionPolicy>(provider, WhiteListFlatFileSetup.RetentionPolicyRole),
            setup.GetOptional<IWhiteListFlatFileArchiveStore>(provider, WhiteListFlatFileSetup.MinistryArchiveStoreRole),
            setup.GetOptions(provider), provider.GetService<TimeProvider>(), WhiteListFlatFileContainerTelemetry.Full<WhiteListFlatFileRefresher>(provider));

    private static WhiteListFlatFileSetup FindSetup(IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return WhiteListFlatFileSetup.Find(builder.Services, builder.Name)
            ?? throw new InvalidOperationException(
                $"The HttpClient '{builder.Name}' isn't a flat-file registration's: call this method on the builder AddOpenUrzednikMFWhiteListFlatFile or AddKeyedOpenUrzednikMFWhiteListFlatFile returns.");
    }

    private static void Configure<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services, string name, Action<TOptions>? configure)
        where TOptions : class
    {
        var options = services.AddOptions<TOptions>(name);
        if (configure is not null)
            options.Configure(configure);
    }

    // ActivatorUtilities, not a cached ObjectFactory: it runs once per role, setup and container, when the singleton is first resolved,
    // never on a check (#360).
    private static TStore Activate<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(IServiceProvider provider, string optionsName)
        where TStore : class
        where TOptions : class
        => ActivatorUtilities.CreateInstance<TStore>(provider, provider.GetRequiredService<IOptionsMonitor<TOptions>>().Get(optionsName));
}
