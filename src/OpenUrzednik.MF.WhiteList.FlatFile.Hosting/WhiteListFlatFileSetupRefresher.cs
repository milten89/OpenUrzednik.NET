using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Hosting;

/// <summary>
/// The refresher and the hot store of one setup (the default one or a key's), for the setup's hosted services: the daily refresh and the
/// repair of damaged days. One per setup and container; it runs one call of the refresher at a time, so a repair and the daily refresh
/// never bring in the same day twice, nor download at the same time.
/// </summary>
/// <param name="scopeFactory">Creates the scope of each call.</param>
/// <param name="serviceKey">The setup's key; <see langword="null"/> for the default setup.</param>
internal sealed class WhiteListFlatFileSetupRefresher(IServiceScopeFactory scopeFactory, string? serviceKey) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The setup's hot store, a singleton that the container disposes.</summary>
    internal IWhiteListFlatFileStore GetStore()
    {
        using var scope = scopeFactory.CreateScope();
        return Get<IWhiteListFlatFileStore>(scope.ServiceProvider);
    }

    /// <summary>
    /// Waits for the setup's call in progress, then makes one <paramref name="call"/> for <paramref name="day"/>. The refresher is resolved
    /// in a scope of the call's own, as it is transient (a client of <c>IHttpClientFactory</c>); the scope disposes what the call resolved.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal async Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RunAsync(
        Func<IWhiteListFlatFileRefresher, DateTime, CancellationToken, Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>>> call, DateOnly day,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
                return await call(Get<IWhiteListFlatFileRefresher>(scope.ServiceProvider), day.ToPublicDate(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private T Get<T>(IServiceProvider services)
        where T : notnull
        => serviceKey is null ? services.GetRequiredService<T>() : services.GetRequiredKeyedService<T>(serviceKey);
}
