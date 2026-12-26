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

namespace OpenUrzednik.Nbp.Tests.Table;

public partial class NbpExchangeRateTableClientTest
{
    [Fact]
    public void Ctor_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act && Assert
        Should.Throw<ArgumentNullException>(() => new NbpExchangeRateTableClient(null!))
            .ParamName.ShouldBe("httpClient");
    }

    [Fact]
    public void CtorWithOptions_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act && Assert
        Should.Throw<ArgumentNullException>(() => new NbpExchangeRateTableClient(null!, new NbpOptions(), new FakeTimeProvider()))
            .ParamName.ShouldBe("httpClient");
    }

    [Fact]
    public async Task Ctor_HttpClientOnly_SendsRequestsToTheDefaultApiUrl()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var sut = new NbpExchangeRateTableClient(httpClient);

        // Act
        await sut.GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://api.nbp.pl/api/exchangerates/tables/a"));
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
        await new NbpExchangeRateTableClient(pastHttpClient).GetAsync(TableType.A, utcToday.AddDays(-1), TestContext.Current.CancellationToken);
        var future = await new NbpExchangeRateTableClient(futureHttpClient).GetAsync(TableType.A, utcToday.AddDays(2), TestContext.Current.CancellationToken);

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
        urlBuilderFactory.GetTableBuilder(Arg.Any<NbpTable>()).Returns(urlBuilder);
        var sut = new NbpExchangeRateTableClient(httpClient, urlBuilderFactory: urlBuilderFactory);

        // Act
        await sut.GetLatestAsync(TableType.A, TestContext.Current.CancellationToken);

        // Assert
        handler.Request.ShouldNotBeNull().RequestUri.ShouldBe(new Uri("https://custom.example.com/latest"));
    }

    [Fact]
    public async Task Ctor_CustomTimeProvider_ValidatesDatesAgainstIt()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound));
        using var httpClient = new HttpClient(handler);
        var sut = new NbpExchangeRateTableClient(httpClient, null, new FakeTimeProvider(new DateTimeOffset(2100, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        var futureForTheSystemClock = new DateOnly(2099, 6, 1);

        // Act
        var result = await sut.GetAsync(TableType.A, futureForTheSystemClock, TestContext.Current.CancellationToken);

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
        var sut = new NbpExchangeRateTableClient(httpClient, options, clock, logger, tracer);
#pragma warning restore CS0618

        // Act: a date before the data fails validation (logged); one in the future for the system clock is sent
        await sut.GetAsync(TableType.A, new DateOnly(1990, 1, 1), TestContext.Current.CancellationToken);
        var result = await sut.GetAsync(TableType.A, new DateOnly(2099, 6, 1), TestContext.Current.CancellationToken);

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
        var sut = new NbpExchangeRateTableClient(httpClient, null, null, new OpenUrzednikTelemetry { Logger = logger, TraceSource = tracer });

        // Act
        await sut.GetAsync(TableType.A, new DateOnly(1990, 1, 1), TestContext.Current.CancellationToken);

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
        Should.Throw<ArgumentException>(() => new NbpExchangeRateTableClient(httpClient, new NbpOptions { ApiUrl = "http://api.nbp.pl/api/" }))
            .ParamName.ShouldBe("options");
    }

    [Fact]
    public void Ctor_Always_LeavesHttpClientUnchanged()
    {
        // Arrange
        using var httpClient = new HttpClient();
        var timeout = httpClient.Timeout;

        // Act
        _ = new NbpExchangeRateTableClient(httpClient, new NbpOptions { ApiUrl = "https://proxy.example.com/", Timeout = TimeSpan.FromSeconds(5) });

        // Assert
        httpClient.BaseAddress.ShouldBeNull();
        httpClient.Timeout.ShouldBe(timeout);
    }
}
