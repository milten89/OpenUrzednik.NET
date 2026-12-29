using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// One flat-file setup of a service collection: the default one or a key's. It is registered as a singleton instance, so a second
/// registration call and each <c>Use…</c> call find it by the name of the setup's <see cref="HttpClient"/> (the builder's
/// <see cref="IHttpClientBuilder.Name"/>), and it holds what those calls chose: how the hot store and the cold cache are built, and
/// which optional services (the ministry archive store, the archive format, the retention policy) the app registered.
/// </summary>
/// <remarks>
/// Only registration code changes it, before the container is built; the services read it when they are first resolved.
/// </remarks>
internal sealed class WhiteListFlatFileSetup
{
    /// <summary>The role of the optional second archive store, which keeps the ministry's original <c>.7z</c> archives.</summary>
    internal const string MinistryArchiveStoreRole = "ministry-archive-store";

    /// <summary>The role of the archive format the cold cache keeps.</summary>
    internal const string ArchiveFormatRole = "archive-format";

    /// <summary>The role of the retention policy of the hot store.</summary>
    internal const string RetentionPolicyRole = "retention-policy";

    private readonly HashSet<string> _roles = new(StringComparer.Ordinal);

    /// <summary>Creates a setup with the built-in disk stores as the hot store and the cold cache.</summary>
    /// <param name="name">The name of the setup's <see cref="HttpClient"/>, unique per setup.</param>
    /// <param name="serviceKey">The key of a keyed setup; <see langword="null"/> for the default one.</param>
    internal WhiteListFlatFileSetup(string name, string? serviceKey)
    {
        Name = name;
        ServiceKey = serviceKey;
        CreateStore = CreateDiskStore;
        CreateArchiveStore = CreateDiskArchiveStore;
    }

    /// <summary>The name of the setup's <see cref="HttpClient"/>.</summary>
    internal string Name { get; }

    /// <summary>
    /// The key the setup's services are registered under, and the name of its <see cref="WhiteListFlatFileOptions"/>;
    /// <see langword="null"/> registers the services without a key and names the default options.
    /// </summary>
    internal string? ServiceKey { get; }

    /// <summary>The name of the hot store's options (of the store's options type).</summary>
    // The roles never end in "/" + another role, so the names of two setups' roles can't be equal.
    internal string StoreOptionsName => Name + "/store";

    /// <summary>The name of the cold cache's options (of the store's options type).</summary>
    internal string ArchiveStoreOptionsName => Name + "/archive-store";

    /// <summary>The name of the ministry archive store's options (of the store's options type).</summary>
    internal string MinistryArchiveStoreOptionsName => Name + "/" + MinistryArchiveStoreRole;

    /// <summary>Builds the hot store; the built-in disk store unless a <c>Use…Store</c> call replaced it.</summary>
    internal Func<IServiceProvider, IWhiteListFlatFileStore> CreateStore { get; set; }

    /// <summary>Builds the cold cache; the built-in disk archive store unless a <c>Use…ArchiveStore</c> call replaced it.</summary>
    internal Func<IServiceProvider, IWhiteListFlatFileArchiveStore> CreateArchiveStore { get; set; }

    /// <summary>The setup's registration in <paramref name="services"/>, or <see langword="null"/> when there is none.</summary>
    internal static WhiteListFlatFileSetup? Find(IServiceCollection services, string name)
    {
        foreach (var descriptor in services)
        {
            // Only this package registers the type, always without a key; ImplementationInstance is null for a keyed descriptor.
            var setup = descriptor.ServiceType == typeof(WhiteListFlatFileSetup) ? descriptor.ImplementationInstance as WhiteListFlatFileSetup : null;
            if (setup is not null && string.Equals(setup.Name, name, StringComparison.Ordinal))
                return setup;
        }

        return null;
    }

    /// <summary>
    /// The default directory of the ministry archive store under <paramref name="localApplicationData"/>, an <c>originals</c> folder
    /// next to the cold cache's <c>cold</c>: the refresher rejects two disk archive stores of one directory. <see langword="null"/>
    /// when the machine has no such folder, so the store's constructor throws its own exception that names the option to set.
    /// </summary>
    internal static string? MinistryArchiveDirectory(string localApplicationData)
        => localApplicationData.Length == 0 ? null : Path.Join(localApplicationData, "OpenUrzednik", "MF.WhiteList.FlatFile", "originals");

    /// <summary>The key of the setup's service in an optional <paramref name="role"/>, unlike any key of the app's own.</summary>
    internal RoleServiceKey RoleKey(string role) => new(Name, role);

    /// <summary>Records that the app registered the service of an optional <paramref name="role"/>.</summary>
    internal void Register(string role) => _roles.Add(role);

    /// <summary>The setup's service of an optional <paramref name="role"/>, or <see langword="null"/> when the app registered none.</summary>
    internal T? GetOptional<T>(IServiceProvider provider, string role)
        where T : class
        => _roles.Contains(role) ? provider.GetRequiredKeyedService<T>(RoleKey(role)) : null;

    /// <summary>The setup's own <typeparamref name="T"/>: without a key in the default setup, else under its key.</summary>
    internal T Get<T>(IServiceProvider provider)
        where T : notnull
        => ServiceKey is null ? provider.GetRequiredService<T>() : provider.GetRequiredKeyedService<T>(ServiceKey);

    /// <summary>The setup's options, read once per container.</summary>
    internal WhiteListFlatFileOptions GetOptions(IServiceProvider provider) => Get<SetupOptions>(provider).Options;

    /// <summary>The built-in hot store, with the setup's disk store options (the profile's read method included) and its logger.</summary>
    internal WhiteListFlatFileDiskStore CreateDiskStore(IServiceProvider provider)
        => new(provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDiskStoreOptions>>().Get(StoreOptionsName),
            WhiteListFlatFileContainerTelemetry.Logging<WhiteListFlatFileDiskStore>(provider));

    /// <summary>The built-in cold cache, with the setup's disk archive store options.</summary>
    private WhiteListFlatFileDiskArchiveStore CreateDiskArchiveStore(IServiceProvider provider)
        => new(provider.GetRequiredService<IOptionsMonitor<WhiteListFlatFileDiskArchiveStoreOptions>>().Get(ArchiveStoreOptionsName));

    /// <summary>The setup's <see cref="WhiteListFlatFileOptions"/>, resolved once per container, as each key's options are.</summary>
    internal sealed class SetupOptions(WhiteListFlatFileOptions options)
    {
        public WhiteListFlatFileOptions Options { get; } = options;
    }

    /// <summary>The key of a setup's service in an optional role: the setup's name and the role.</summary>
    /// <param name="Setup">The name of the setup's <see cref="HttpClient"/>.</param>
    /// <param name="Role">The role.</param>
    internal sealed record RoleServiceKey(string Setup, string Role);
}
