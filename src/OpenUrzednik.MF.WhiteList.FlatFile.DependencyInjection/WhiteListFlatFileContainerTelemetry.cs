using System.Diagnostics.Metrics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Diagnostics;
using OpenUrzednik.Extensions.Logging;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// The telemetry each component this package builds gets (ADR-0025, #333): a logger of the registered <see cref="ILoggerFactory"/>
/// categorised by the component's own type, the shared <see cref="WhiteListFlatFileTelemetry.SourceName"/> trace source and the
/// container's metrics.
/// </summary>
internal static class WhiteListFlatFileContainerTelemetry
{
    private static IOpenUrzednikTraceSource TraceSource => ActivityTraceSource.GetShared(WhiteListFlatFileTelemetry.SourceName);

    /// <summary>A logger, trace source and metrics for a component of type <typeparamref name="TComponent"/>.</summary>
    internal static OpenUrzednikTelemetry Full<TComponent>(IServiceProvider provider)
        => new() { Logger = CreateLogger<TComponent>(provider), TraceSource = TraceSource, Metrics = provider.GetRequiredService<ContainerMetrics>().Metrics };

    /// <summary>A logger only, for a component that starts no spans and records no metrics (the disk store).</summary>
    internal static OpenUrzednikTelemetry Logging<TComponent>(IServiceProvider provider) => new() { Logger = CreateLogger<TComponent>(provider) };

    private static IOpenUrzednikLogger? CreateLogger<TComponent>(IServiceProvider provider)
        => provider.GetService<ILoggerFactory>()?.CreateOpenUrzednikLogger<TComponent>();

    // The metrics of one container (ADR-0025): its IMeterFactory's OpenUrzednik.MF.WhiteList.FlatFile meter when it has a factory (on
    // .NET 8 and later AddHttpClient registers one), else the shared meter. A singleton, so the container's components share one set of
    // instruments, also across keyed setups.
    internal sealed class ContainerMetrics(IServiceProvider provider)
    {
        public IOpenUrzednikMetrics Metrics { get; } = For(provider.GetService<IMeterFactory>());

        // A method of its own, so a test can pass no factory on .NET too, where AddHttpClient always registers one (and needs it).
        internal static IOpenUrzednikMetrics For(IMeterFactory? meterFactory)
            => meterFactory is not null
                ? MeterMetrics.Create(meterFactory, WhiteListFlatFileTelemetry.SourceName)
                : MeterMetrics.GetShared(WhiteListFlatFileTelemetry.SourceName);
    }
}
