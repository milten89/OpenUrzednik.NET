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

namespace OpenUrzednik.Nbp.Tests.Gold;

public partial class NbpGoldPriceClientTest
{
    private static HttpClient CreateHttpClient(Faker faker, HttpResponseMessage response, out SentRequest handler)
    {
        var baseAddress = faker.Internet.UrlWithPath("https").TrimEnd('/') + '/';
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        return new HttpClient(stub) { BaseAddress = new Uri(baseAddress) };
    }

    private static NbpGoldPriceClient CreateApiClient(HttpClient httpClient, INbpUrlBuilder urlBuilder,
        IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
        => CreateApiClientWithClock(httpClient, urlBuilder, TestClock.FarFuture(), logger, tracer);

    private static NbpGoldPriceClient CreateApiClientWithClock(HttpClient httpClient, INbpUrlBuilder urlBuilder,
        TimeProvider timeProvider, IOpenUrzednikLogger? logger = null, IOpenUrzednikTraceSource? tracer = null)
    {
        var urlBuilderFactory = Substitute.For<INbpUrlBuilderFactory>();
        urlBuilderFactory.GetGoldBuilder().Returns(urlBuilder);

        return new NbpGoldPriceClient(httpClient, urlBuilderFactory: urlBuilderFactory, timeProvider: timeProvider, logger: logger, traceSource: tracer);
    }

    private static HttpResponseMessage CreateJsonResponse(HttpStatusCode statusCode, GoldPriceDto[] dtos)
        => new(statusCode) { Content = JsonContent.Create(dtos, NbpJsonContext.Default.GoldPriceDtoArray) };
}
