using Microsoft.Extensions.DependencyInjection;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// Marks the daily refresh of one setup (the default one or a key's) as registered. It is registered as a singleton instance, so a
/// second registration call finds it and adds no second hosted service.
/// </summary>
internal sealed class WhiteListFlatFileDailyRefreshRegistration
{
    /// <summary>Creates the marker of a setup.</summary>
    /// <param name="serviceKey">The setup's key; <see langword="null"/> for the default setup.</param>
    internal WhiteListFlatFileDailyRefreshRegistration(string? serviceKey) => ServiceKey = serviceKey;

    /// <summary>The setup's key; <see langword="null"/> for the default setup.</summary>
    internal string? ServiceKey { get; }

    /// <summary>Whether <paramref name="services"/> has the daily refresh of the setup with <paramref name="serviceKey"/>.</summary>
    internal static bool IsRegistered(IServiceCollection services, string? serviceKey)
    {
        foreach (var descriptor in services)
        {
            // Only this package registers the type, always without a key; ImplementationInstance is null for a keyed descriptor.
            var registration = descriptor.ServiceType == typeof(WhiteListFlatFileDailyRefreshRegistration)
                ? descriptor.ImplementationInstance as WhiteListFlatFileDailyRefreshRegistration
                : null;
            if (registration is not null && string.Equals(registration.ServiceKey, serviceKey, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
