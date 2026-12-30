using System.Net;
using System.Net.Mime;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.IntegrationTests.WireMock;
using OpenUrzednik.MF.WhiteList;
using OpenUrzednik.Transport.Http;

using Polly;
using Polly.CircuitBreaker;

using Shouldly;

using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace OpenUrzednik.IntegrationTests.MF.WhiteList.WireMock;

// AddOpenUrzednikMFWhiteList() with Microsoft's resilience handlers and the filter its README shows (WhiteListRetry): retries work over
// the network, the filter keeps 429 from being retried, and rejections come back as errors.
// End-to-end through the DI registration, so not split into one file per method.
public sealed class WhiteListDependencyInjectionWireMockTest : IDisposable
{
    private const string Nip = "7368125416";
    private const string NipPath = "/api/search/nip/" + Nip;
    private const string Scenario = "recovery";
    private const string Recovered = "recovered";

    // The container's clock: the resilience handlers' timeouts, delays and circuit breaker run on it, so no handler timer runs on the real
    // clock, and the client checks the date against it.
    // Every call goes through HangGuard, so a handler that waits on this clock fails the test at the guard instead of hanging it.
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    // The day before Now. WireMock answers by path only.
    private static readonly DateTime Date = Now.UtcDateTime.Date.AddDays(-1);

    // The standard handler's default total timeout (HttpStandardResilienceOptions.TotalRequestTimeout).
    private static readonly TimeSpan TotalRequestTimeout = new HttpStandardResilienceOptions().TotalRequestTimeout.Timeout;

    private readonly WireMockServer _server = LoopbackWireMockServer.StartHttps();
    private readonly FakeTimeProvider _clock = new(Now);
    private ServiceProvider? _provider;

    // The container gets the fake clock. configureServices runs before AddOpenUrzednikMFWhiteList(), configureHttpClient on the builder
    // it returns.
    private IWhiteListClient CreateSut(Action<IHttpClientBuilder>? configureHttpClient = null, Action<IServiceCollection>? configureServices = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(_clock);
        configureServices?.Invoke(services);
        var builder = services.AddOpenUrzednikMFWhiteList(options => options.ApiUrl = _server.Urls[0] + "/")
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            });
        configureHttpClient?.Invoke(builder);
        _provider?.Dispose();
        _provider = services.BuildServiceProvider();
        return _provider.GetRequiredService<IWhiteListClient>();
    }

    // The standard handler with the README's filter; the retries don't wait, so the fake clock needs no advancing.
    private static void AddStandardHandlerWithTheFilter(IHttpClientBuilder builder, Action<HttpStandardResilienceOptions>? configure = null)
        => builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.ShouldHandle = args => args.Outcome.Result is { } response
                ? WhiteListRetry.ShouldRetryAsync(response, args.Context.CancellationToken)
                : new ValueTask<bool>(HttpClientResiliencePredicates.IsTransient(args.Outcome));
            configure?.Invoke(options);
        });

    // The first request gets the failure, the next ones the captured subject.
    private void GivenFailureThenSubject(IResponseBuilder failure)
    {
        _server.Given(Request.Create().WithPath(NipPath).UsingGet()).InScenario(Scenario).WillSetStateTo(Recovered).RespondWith(failure);
        _server.Given(Request.Create().WithPath(NipPath).UsingGet()).InScenario(Scenario).WhenStateIs(Recovered)
            .RespondWith(Response.Create()
                .WithStatusCode(HttpStatusCode.OK)
                .WithHeader("Content-Type", MediaTypeNames.Application.Json)
                .WithBody(WhiteListFixtures.Load("search-nip.json")));
    }

    [Fact]
    public async Task SearchByNipAsync_NoResilienceHandler_ReturnsTheFirstFailure()
    {
        // Arrange
        _server.GivenStatus(NipPath, HttpStatusCode.ServiceUnavailable);

        // Act
        var result = await HangGuard.WaitAsync(CreateSut().SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListServiceUnavailableError>()
            .Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(503);
        _server.LogEntries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task SearchByNipAsync_StandardHandlerAndOne503_RetriesAndSucceeds()
    {
        // Arrange
        GivenFailureThenSubject(Response.Create().WithStatusCode(HttpStatusCode.ServiceUnavailable));
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));

        // Act
        var result = await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Subject.Nip.ShouldBe("3245174504");
        _server.LogEntries.Count.ShouldBe(2);
    }

    // The filter reads the code from the body the network delivers.
    [Fact]
    public async Task SearchByNipAsync_StandardHandlerAndOne400Wl195_RetriesAndSucceeds()
    {
        // Arrange: the body is built from the error table (WL-195, "repeat the query"), not captured
        GivenFailureThenSubject(Response.Create()
            .WithStatusCode(HttpStatusCode.BadRequest)
            .WithHeader("Content-Type", MediaTypeNames.Application.Json)
            .WithBody(WhiteListFixtures.Load("error-400-wl-195.from-error-table.json")));
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));

        // Act
        var result = await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Subject.Nip.ShouldBe("3245174504");
        _server.LogEntries.Count.ShouldBe(2);
    }

    // The filter reads the code from the body the network delivers and puts it back, so the client's error mapping reads it again.
    [Fact]
    public async Task SearchByNipAsync_StandardHandlerAnd400NotWorthRetrying_ReturnsBadRequestErrorWithTheCodeAfterOneRequest()
    {
        // Arrange
        _server.GivenFixtureForAnyQuery(NipPath, "error-400-wl-118.json", HttpStatusCode.BadRequest);
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));

        // Act
        var result = await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListBadRequestError>();
        error.WhiteListCode.ShouldBe("WL-118");
        error.Message.ShouldBe($"MF White List API rejected the request to {_server.Urls[0]}/api/search/nip/{{nip}}: WL-118 Data sprzed zakresu rejestru.");
        error.Metadata[HttpStatusExtensions.StatusCodeMetadataKey].ShouldBe(400);
        _server.LogEntries.Count.ShouldBe(1);
    }

    // The filter doesn't retry a 429 (the IP may be blocked until midnight), so the client gets the server's answer at once.
    [Fact]
    public async Task SearchByNipAsync_StandardHandlerAnd429WithRetryAfter_ReturnsRateLimitErrorAfterOneRequest()
    {
        // Arrange
        _server.GivenRetryAfter(NipPath, "1");
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));

        // Act
        var result = await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListRateLimitExceededError>();
        error.WhiteListCode.ShouldBe("WL-191");
        error.RetryAfter.ShouldBe(TimeSpan.FromSeconds(1));
        _server.LogEntries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task SearchByNipAsync_StandardHandlerTimesOut_ReturnsRequestTimeoutError()
    {
        // Arrange: the handler's default timeouts (10 s per attempt, 30 s in total) on the container's clock
        using var response = new HeldResponse(_server, NipPath);
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));

        // Act: the total timeout passes on the container's clock once the server holds the request
        var call = sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken);
        await response.ReceivedAsync();
        _clock.Advance(TotalRequestTimeout);
        var result = await HeldResponse.WithoutTheResponse(call);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<RequestTimeoutError>();
        // The handler's limit isn't HttpClient.Timeout or the request deadline, so the error doesn't name one.
        error.Timeout.ShouldBeNull();
        var cancelled = error.Exception.ShouldBeAssignableTo<OperationCanceledException>();
        cancelled.ShouldNotBeNull();
#if NET
        // .NET Framework's HttpClient replaces a cancellation with a new exception, so the rejection is only kept on .NET.
        cancelled.InnerException.ShouldBeOfType<Polly.Timeout.TimeoutRejectedException>();
#endif
    }

    // The rejection handler turns the handler's timeouts into errors, but the caller's own cancellation still throws.
    [Fact]
    public async Task SearchByNipAsync_StandardHandlerAndCancelledBeforeTimeout_ThrowsOperationCanceledException()
    {
        // Arrange: the handler's default timeouts on the container's clock, which the test doesn't advance
        using var response = new HeldResponse(_server, NipPath);
        var sut = CreateSut(builder => AddStandardHandlerWithTheFilter(builder));
        using var cts = new CancellationTokenSource();

        // Act: the caller cancels once the server holds the request
        var call = sut.SearchByNipAsync(Nip, Date, cts.Token);
        await response.ReceivedAsync();
        await cts.CancelAsync();

        // Assert: the call ends while the server still holds the response
        await Should.ThrowAsync<OperationCanceledException>(HeldResponse.WithoutTheResponse(call));
    }

    private static void AddCircuitBreaker(IHttpClientBuilder builder)
        => builder.AddResilienceHandler("circuit-breaker", pipeline => pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            MinimumThroughput = 2,
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = TimeSpan.FromSeconds(30),
        }));

    public static TheoryData<string> CircuitBreakerPlacements => ["returned builder", "client defaults", "before registration"];

    // The rejection handler must stay outermost wherever the app adds resilience.
    [Theory]
    [MemberData(nameof(CircuitBreakerPlacements))]
    public async Task SearchByNipAsync_CircuitBreakerOpen_ReturnsServiceUnavailableErrorWithoutRequest(string placement)
    {
        // Arrange
        _server.GivenStatus(NipPath, HttpStatusCode.ServiceUnavailable);
        var sut = placement switch
        {
            "returned builder" => CreateSut(AddCircuitBreaker),
            "client defaults" => CreateSut(configureServices: services => services.ConfigureHttpClientDefaults(AddCircuitBreaker)),
            _ => CreateSut(configureServices: services => AddCircuitBreaker(services.AddHttpClient(WhiteListServiceCollectionExtensions.HttpClientName))),
        };
        await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));
        await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Act
        var result = await HangGuard.WaitAsync(sut.SearchByNipAsync(Nip, Date, TestContext.Current.CancellationToken));

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<ServiceUnavailableError>();
        error.Exception.ShouldBeOfType<HttpRequestException>().InnerException.ShouldBeAssignableTo<BrokenCircuitException>();
        _server.LogEntries.Count.ShouldBe(2);
    }

    public void Dispose()
    {
        _provider?.Dispose();
        _server.Dispose();
    }
}
