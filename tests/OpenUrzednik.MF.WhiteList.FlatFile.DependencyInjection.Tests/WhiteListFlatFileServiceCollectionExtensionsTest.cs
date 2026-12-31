using System.Net;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Http.DependencyInjection;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// Shared helpers; tests are in one file per method. Each test keeps the stores and the work directory in its own temporary folder,
// and the stub primary handler answers every download with the ministry's test day (the flat-file tests' valid.7z fixture).
public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest : IDisposable
{
    // The fixture's pair of the ministry's test day, on the exempt list (tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/MinistryTestPairs.cs).
    private const string Nip = "1120000411";
    private const string Account = "33144010558221640315760086";

    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixture's day.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private static readonly byte[] Archive = ReadFixture("valid.7z");

    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string WorkDirectory => _root.File("work");

    // The default setup on the built-in disk stores in the test's folder, with a fake clock on the fixture's day.
    private ServiceProvider BuildProvider(Action<IHttpClientBuilder>? configure = null, Action<IServiceCollection>? configureServices = null,
        Action<WhiteListFlatFileOptions>? configureOptions = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        configureServices?.Invoke(services);
        var builder = OnTestFolders(services.AddOpenUrzednikMFWhiteListFlatFile(options =>
        {
            options.WorkDirectory = WorkDirectory;
            configureOptions?.Invoke(options);
        }), "hot", "cold");
        configure?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    // The built-in disk stores in folders of the test's own, and the fixture as every download.
    private IHttpClientBuilder OnTestFolders(IHttpClientBuilder builder, string hot, string cold)
        => builder.ConfigurePrimaryHttpMessageHandler(ArchiveHandler)
            .UseOpenUrzednikMFWhiteListFlatFileStore<WhiteListFlatFileDiskStore, WhiteListFlatFileDiskStoreOptions>(options => options.Directory = _root.File(hot))
            .UseOpenUrzednikMFWhiteListFlatFileArchiveStore<WhiteListFlatFileDiskArchiveStore, WhiteListFlatFileDiskArchiveStoreOptions>(
                options => options.Directory = _root.File(cold));

    private static DelegatingStubHttpMessageHandler ArchiveHandler()
        => new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Archive) }));

    // A provider of one client the app registers itself; the stub stands in for a resilience handler that rejects every request.
    private static ServiceProvider BuildOwnClientProvider(Exception rejection, Action<IHttpClientBuilder> configure)
    {
        var services = new ServiceCollection();
        var builder = services.AddHttpClient(OwnClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHttpMessageHandler((_, _) => throw rejection));
        configure(builder);
        return services.BuildServiceProvider();
    }

    private const string OwnClientName = "own-flat-file";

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

    private static async Task RefreshAsync(IServiceProvider provider, object? serviceKey = null)
    {
        var refresher = serviceKey is null ? provider.GetRequiredService<IWhiteListFlatFileRefresher>() : provider.GetRequiredKeyedService<IWhiteListFlatFileRefresher>(serviceKey);
        var result = await refresher.RefreshAsync(Day, Token);
        if (!result.IsSuccess)
            throw new InvalidOperationException("The refresh failed: " + string.Join("; ", result.Errors.Select(error => error.Message)));
    }

    private static string FileName(string path) => Path.GetFileName(path);

    private static byte[] ReadFixture(string name)
    {
        using var stream = typeof(WhiteListFlatFileServiceCollectionExtensionsTest).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The {name} fixture isn't embedded.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class PassThroughHandler : DelegatingHandler;
}
