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

namespace OpenUrzednik.Nbp.Tests.Table;

public partial class NbpExchangeRateTableClientTest
{
    private static HttpClient CreateHttpClient(Faker faker, HttpResponseMessage response, out SentRequest handler)
    {
        var baseAddress = faker.Internet.UrlWithPath("https").TrimEnd('/') + '/';
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        return new HttpClient(stub) { BaseAddress = new Uri(baseAddress) };
    }

    private static NbpExchangeRateTableClient CreateApiClient(HttpClient httpClient, NbpTable table, INbpUrlBuilder urlBuilder,
        IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
        => CreateApiClientWithClock(httpClient, table, urlBuilder, TestClock.FarFuture(), logger, tracer);

    private static NbpExchangeRateTableClient CreateApiClientWithClock(HttpClient httpClient, NbpTable table, INbpUrlBuilder urlBuilder,
        TimeProvider timeProvider, IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
    {
        var urlBuilderFactory = Substitute.For<INbpUrlBuilderFactory>();
        urlBuilderFactory.GetTableBuilder(table).Returns(urlBuilder);

        return new NbpExchangeRateTableClient(httpClient, urlBuilderFactory: urlBuilderFactory, timeProvider: timeProvider, logger: logger, traceSource: tracer);
    }

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, ExchangeRateTableDto[] dtos)
        => new(statusCode) { Content = JsonContent.Create(dtos, NbpJsonContext.Default.ExchangeRateTableDtoArray) };

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, BuySellExchangeRateTableDto[] dtos)
        => new(statusCode) { Content = JsonContent.Create(dtos, NbpJsonContext.Default.BuySellExchangeRateTableDtoArray) };
}
