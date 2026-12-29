using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Http.DependencyInjection;
using OpenUrzednik.TestCommon;
using OpenUrzednik.Transport.Http;

using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection.Tests;

// The stub primary handler throws what a resilience handler throws when it rejects a request; the package's handler sits outside it.
public sealed partial class WhiteListFlatFileServiceCollectionExtensionsTest
{
    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_TimeoutRejection_ReturnsRequestTimeoutError()
    {
        // Arrange
        using var provider = BuildOwnClientProvider(new TimeoutRejectedException(), builder => builder.AddOpenUrzednikMFWhiteListFlatFileRejectionHandler());
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(OwnClientName);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = WorkDirectory }, new FakeTimeProvider(Now));

        // Act
        var result = await sut.DownloadAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>();
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_BrokenCircuit_ReturnsServiceUnavailableError()
    {
        // Arrange
        using var provider = BuildOwnClientProvider(new BrokenCircuitException(), builder => builder.AddOpenUrzednikMFWhiteListFlatFileRejectionHandler());
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(OwnClientName);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = WorkDirectory }, new FakeTimeProvider(Now));

        // Act
        var result = await sut.DownloadAsync(Day, Token);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ServiceUnavailableError>();
        error.Metadata.ContainsKey(HttpStatusExtensions.StatusCodeMetadataKey).ShouldBeFalse();
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_NotAdded_RejectionIsThrown()
    {
        // Arrange
        using var provider = BuildOwnClientProvider(new BrokenCircuitException(), _ => { });
        using var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(OwnClientName);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = WorkDirectory }, new FakeTimeProvider(Now));

        // Act & Assert
        await Should.ThrowAsync<BrokenCircuitException>(() => sut.DownloadAsync(Day, Token));
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_RateLimiterOnTheRegisteredClient_ReturnsServiceUnavailableError()
    {
        // Arrange: the builder AddOpenUrzednikMFWhiteListFlatFile returns has the handler already.
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddOpenUrzednikMFWhiteListFlatFile(options => options.WorkDirectory = WorkDirectory)
            .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHttpMessageHandler((_, _) => throw new RateLimiterRejectedException()));
        using var provider = services.BuildServiceProvider();

        // Act
        var result = await provider.GetRequiredService<WhiteListFlatFileDownloadClient>().DownloadAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ServiceUnavailableError>().Exception.ShouldNotBeNull()
            .InnerException.ShouldBeOfType<RateLimiterRejectedException>();
    }

    [Fact]
    public async Task AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_TimeoutOnTheKeysClient_ReturnsRequestTimeoutError()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        services.AddKeyedOpenUrzednikMFWhiteListFlatFile("tenant", options => options.WorkDirectory = WorkDirectory)
            .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHttpMessageHandler((_, _) => throw new TimeoutRejectedException()));
        using var provider = services.BuildServiceProvider();

        // Act
        var result = await provider.GetRequiredKeyedService<WhiteListFlatFileDownloadClient>("tenant").DownloadAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>();
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_CalledTwice_AddsOneHandler()
    {
        // Arrange
        using var provider = BuildOwnClientProvider(new BrokenCircuitException(),
            builder => builder.AddOpenUrzednikMFWhiteListFlatFileRejectionHandler().AddOpenUrzednikMFWhiteListFlatFileRejectionHandler());

        // Act
        var count = CountRejectionHandlers(provider, OwnClientName);

        // Assert
        count.ShouldBe(1);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_OnAddOpenUrzednikMFWhiteListFlatFileBuilder_AddsNoSecondHandler()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddOpenUrzednikMFWhiteListFlatFile().AddOpenUrzednikMFWhiteListFlatFileRejectionHandler();
        using var provider = services.BuildServiceProvider();

        // Act
        var count = CountRejectionHandlers(provider, WhiteListFlatFileServiceCollectionExtensions.HttpClientName);

        // Assert
        count.ShouldBe(1);
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_HandlerAddedBefore_StaysOutermost()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddHttpClient(OwnClientName)
            .AddHttpMessageHandler(() => new PassThroughHandler())
            .AddOpenUrzednikMFWhiteListFlatFileRejectionHandler();
        using var provider = services.BuildServiceProvider();

        // Act
        var handlers = GetDelegatingHandlers(provider, OwnClientName);

        // Assert
        handlers.Count.ShouldBe(2);
        handlers[0].ShouldBeOfType<ResilienceRejectionHandler>();
        handlers[1].ShouldBeOfType<PassThroughHandler>();
    }

    [Fact]
    public void AddOpenUrzednikMFWhiteListFlatFileRejectionHandler_NullBuilder_ThrowsArgumentNullException()
    {
        // Arrange
        IHttpClientBuilder builder = null!;

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => builder.AddOpenUrzednikMFWhiteListFlatFileRejectionHandler())
            .ParamName.ShouldBe("builder");
    }
}
