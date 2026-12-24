using System.Net;
using System.Net.Http.Json;

using Bogus;

using NSubstitute;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Nbp.Common;
using OpenUrzednik.Nbp.Dto;
using OpenUrzednik.Nbp.Tests.Extensions;
using OpenUrzednik.Nbp.UrlBuilder;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.Nbp.Tests.Currency;

public partial class NbpCurrencyExchangeRateClientTest
{
    private static HttpClient CreateHttpClient(Faker faker, HttpResponseMessage response, out SentRequest handler)
    {
        var baseAddress = faker.Internet.UrlWithPath("https").TrimEnd('/') + '/';
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        return new HttpClient(stub) { BaseAddress = new Uri(baseAddress) };
    }

    private static INbpUrlBuilderFactory CreateUrlBuilderFactory(NbpTable table, string currency, INbpUrlBuilder urlBuilder)
    {
        var urlBuilderFactory = Substitute.For<INbpUrlBuilderFactory>();
        urlBuilderFactory.GetCurrencyBuilder(table, currency).Returns(urlBuilder);
        return urlBuilderFactory;
    }

    private static NbpCurrencyExchangeRateClient CreateApiClient(HttpClient httpClient, INbpUrlBuilderFactory urlBuilderFactory,
        IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
        => CreateApiClientWithClock(httpClient, urlBuilderFactory, TestClock.FarFuture(), logger, tracer);

    private static NbpCurrencyExchangeRateClient CreateApiClientWithClock(HttpClient httpClient, INbpUrlBuilderFactory urlBuilderFactory,
        TimeProvider timeProvider, IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
        => new(httpClient, urlBuilderFactory: urlBuilderFactory, timeProvider: timeProvider, logger: logger, traceSource: tracer);

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, CurrencyExchangeRatesDto dtos)
        => new(statusCode) { Content = JsonContent.Create(dtos, NbpJsonContext.Default.CurrencyExchangeRatesDto) };

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, BuySellCurrencyExchangeRatesDto dtos)
        => new(statusCode) { Content = JsonContent.Create(dtos, NbpJsonContext.Default.BuySellCurrencyExchangeRatesDto) };
}
