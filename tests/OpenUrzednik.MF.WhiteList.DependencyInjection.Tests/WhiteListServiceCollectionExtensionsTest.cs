using System.Globalization;
using System.Net;
using System.Net.Mime;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

using OpenUrzednik.Http.DependencyInjection;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.DependencyInjection.Tests;

// Shared helpers; tests are in one file per method.
public sealed partial class WhiteListServiceCollectionExtensionsTest
{
    private const string Nip = "3245174504";

    // Yesterday on the real clock: the clients get no TimeProvider here, so they check the date against the real today, and a fixed day
    // would fall out of the list's five-year range one day.
    private static readonly DateTime Date = TimeProvider.System.GetUtcNow().UtcDateTime.Date.AddDays(-1);

    // Date as the request's date parameter.
    private static readonly string Day = Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // A body captured from the API (tests/OpenUrzednik.IntegrationTests/MF/WhiteList/Fixtures), linked into this project.
    private static readonly string SearchNipJson = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Fixtures", "search-nip.json"));

    // Registers the clients with a stub primary handler, so no request leaves the test.
    // The stub returns one response, which the client disposes, so each test makes one request.
    // The test owns the handler and disposes it after the provider, whatever IHttpClientFactory does with it first.
    private static StubHttpMessageHandler Stub(HttpResponseMessage? response = null)
        => new(response ?? Json(SearchNipJson));

    private static ServiceProvider BuildProvider(StubHttpMessageHandler handler, Action<IServiceCollection>? configureServices = null)
    {
        var services = new ServiceCollection();
        configureServices?.Invoke(services);
        services.AddOpenUrzednikMFWhiteList().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private const string OwnClientName = "own-white-list";

    // A client the app registers itself; the stub stands in for a resilience handler that rejects every request.
    private static ServiceProvider BuildOwnClientProvider(Exception rejection, Action<IHttpClientBuilder> configure)
    {
        var services = new ServiceCollection();
        var builder = services.AddHttpClient(OwnClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHttpMessageHandler((_, _) => throw rejection));
        configure(builder);
        return services.BuildServiceProvider();
    }

    // The app's handlers in order, without the factory's own lifetime wrapper around them.
    private static List<DelegatingHandler> GetDelegatingHandlers(IServiceProvider provider, string name)
    {
        var handlers = new List<DelegatingHandler>();
        for (HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
             handler is DelegatingHandler delegating;
             handler = delegating.InnerHandler)
        {
            if (delegating.GetType().Assembly != typeof(IHttpClientFactory).Assembly)
                handlers.Add(delegating);
        }

        return handlers;
    }

    private static int CountRejectionHandlers(IServiceProvider provider, string name)
        => GetDelegatingHandlers(provider, name).Count(handler => handler is ResilienceRejectionHandler);

    private sealed class PassThroughHandler : DelegatingHandler;


    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json) };
}
