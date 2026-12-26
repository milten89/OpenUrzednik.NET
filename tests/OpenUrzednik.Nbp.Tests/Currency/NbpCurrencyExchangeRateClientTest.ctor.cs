using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Nbp.Common;
using OpenUrzednik.Nbp.Table;
using OpenUrzednik.Nbp.UrlBuilder;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;
using OpenUrzednik.Transport.Http;

using Shouldly;

namespace OpenUrzednik.Nbp.Tests.Currency;

public partial class NbpCurrencyExchangeRateClientTest
{
    [Fact]
    public void Ctor_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act && Assert
        Should.Throw<ArgumentNullException>(() => new NbpCurrencyExchangeRateClient(null!))
            .ParamName.ShouldBe("httpClient");
    }

    [Fact]
    public void CtorWithOptions_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act && Assert
        Should.Throw<ArgumentNullException>(() => new NbpCurrencyExchangeRateClient(null!, new NbpOptions(), new FakeTimeProvider()))
            .ParamName.ShouldBe("httpClient");
    }

    [Fact]
    public async Task Ctor_HttpClientOnly_SendsRequestsToTheDefaultApiUrl()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var sut = new NbpCurrencyExchangeRateClient(httpClient);

        // Act
        await sut.GetLatestAsync("USD", TableType.A, TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://api.nbp.pl/api/exchangerates/rates/a/USD"));
    }

    [Fact]
    public async Task Ctor_HttpClientOnly_ValidatesDatesAgainstTheSystemClock()
    {
        // Arrange
        // Warsaw's date is the UTC date or the next day, so yesterday (UTC) is always past and the day after tomorrow always future.
        var utcToday = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime);
        var pastHandler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var pastHttpClient = new HttpClient(pastHandler);
        var futureHandler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var futureHttpClient = new HttpClient(futureHandler);

        // Act
        await new NbpCurrencyExchangeRateClient(pastHttpClient).GetAsync("USD", utcToday.AddDays(-1), cancellationToken: TestContext.Current.CancellationToken);
        var future = await new NbpCurrencyExchangeRateClient(futureHttpClient).GetAsync("USD", utcToday.AddDays(2), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        pastHandler.Request.ShouldNotBeNull();
        future.Errors.ShouldHaveSingleItem().ShouldBeOfType<ValidationError<DateTime>>();
        futureHandler.Request.ShouldBeNull();
    }

    [Fact]
    public async Task Ctor_CustomUrlBuilderFactory_SendsRequestsToItsUrls()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var urlBuilder = Substitute.For<INbpUrlBuilder>();
        urlBuilder.Latest().Returns("https://custom.example.com/latest");
        var urlBuilderFactory = Substitute.For<INbpUrlBuilderFactory>();
        urlBuilderFactory.GetCurrencyBuilder(Arg.Any<NbpTable>(), Arg.Any<string>()).Returns(urlBuilder);
        var sut = new NbpCurrencyExchangeRateClient(httpClient, urlBuilderFactory: urlBuilderFactory);

        // Act
        await sut.GetLatestAsync("USD", TableType.A, TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://custom.example.com/latest"));
    }

    [Fact]
    public async Task Ctor_ApiUrlAndRewritingHandler_SendsRequestsToTheGatewayPaths()
    {
        // Arrange: the "API gateways" recipe from the NBP README.
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(new GatewayHandler { InnerHandler = handler });
        var sut = new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions { ApiUrl = "https://gateway.example.com/nbp/" });

        // Act
        await sut.GetLatestAsync("USD", TableType.A, TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://gateway.example.com/nbp/fx/rates/a/USD?api-version=1"));
    }

    [Fact]
    public async Task Ctor_CustomTimeProvider_ValidatesDatesAgainstIt()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var sut = new NbpCurrencyExchangeRateClient(httpClient, null, new FakeTimeProvider(new DateTimeOffset(2100, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        var futureForTheSystemClock = new DateOnly(2099, 6, 1);

        // Act
        var result = await sut.GetAsync("USD", futureForTheSystemClock, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpNotFoundError>(); // from the stub
        handler.Request.ShouldNotBeNull();
    }

    [Fact]
    public async Task Ctor_Obsolete_PassesOptionsClockAndTelemetryOn()
    {
        // Arrange: the 1.0 constructor, obsolete until 2.0, still forwards every argument
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var (logger, _, tracer) = CreateTelemetrySubstitutes();
        logger.IsEnabled(OpenUrzednikLogLevel.Debug).Returns(true);
        var options = new NbpOptions { ApiUrl = "https://gateway.example.com/nbp/" };
        var clock = new FakeTimeProvider(new DateTimeOffset(2100, 1, 1, 12, 0, 0, TimeSpan.Zero));
#pragma warning disable CS0618 // the obsolete constructor is what this test checks
        var sut = new NbpCurrencyExchangeRateClient(httpClient, options, clock, logger, tracer);
#pragma warning restore CS0618

        // Act: a date before the data fails validation (logged); one in the future for the system clock is sent
        await sut.GetAsync("USD", new DateOnly(1990, 1, 1), cancellationToken: TestContext.Current.CancellationToken);
        var result = await sut.GetAsync("USD", new DateOnly(2099, 6, 1), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        logger.Received(1).Log(OpenUrzednikLogLevel.Debug, NbpEvents.ValidationFailed, null, "Validation failed for {operation}", "operation", Arg.Any<string>());
        tracer.ReceivedStartSpan();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<HttpNotFoundError>(); // from the stub
        handler.Request.ShouldNotBeNull().RequestUri.ShouldNotBeNull().Host.ShouldBe("gateway.example.com");
    }

    [Fact]
    public async Task Ctor_CustomTelemetry_LogsAndTracesThroughIt()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var (logger, _, tracer) = CreateTelemetrySubstitutes();
        logger.IsEnabled(OpenUrzednikLogLevel.Debug).Returns(true);
        var sut = new NbpCurrencyExchangeRateClient(httpClient, null, null, new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        await sut.GetAsync("USD", new DateOnly(1990, 1, 1), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        tracer.ReceivedStartSpan(1);
        logger.Received(1).Log(OpenUrzednikLogLevel.Debug, NbpEvents.ValidationFailed, null, "Validation failed for {operation}", "operation", Arg.Any<string>());
    }

    [Fact]
    public void Ctor_InvalidOptions_ThrowsArgumentException()
    {
        // Arrange
        using var httpClient = new HttpClient();

        // Act && Assert
        Should.Throw<ArgumentException>(() => new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions { ApiUrl = "http://api.nbp.pl/api/" }))
            .ParamName.ShouldBe("options");
    }

    [Fact]
    public void Ctor_Always_LeavesHttpClientUnchanged()
    {
        // Arrange
        using var httpClient = new HttpClient();
        var timeout = httpClient.Timeout;

        // Act
        _ = new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions { ApiUrl = "https://proxy.example.com/", Timeout = TimeSpan.FromSeconds(5) });

        // Assert
        httpClient.BaseAddress.ShouldBeNull();
        httpClient.Timeout.ShouldBe(timeout);
    }

    private sealed class GatewayHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = new UriBuilder(request.RequestUri!);
            uri.Path = uri.Path.Replace("/exchangerates/", "/fx/", StringComparison.Ordinal);
            uri.Query = string.IsNullOrEmpty(uri.Query) ? "api-version=1" : uri.Query.TrimStart('?') + "&api-version=1";
            request.RequestUri = uri.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }
}
