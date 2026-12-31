using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.IntegrationTests.WireMock;
using OpenUrzednik.Nbp;

using WireMock.Server;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

public sealed partial class NbpCurrencyExchangeRateClientWireMockTest : IDisposable
{
    private const string BasePath = "/exchangerates/rates";

    private readonly WireMockServer _server = LoopbackWireMockServer.StartHttps();
    private readonly List<HttpClient> _httpClients = new();

    // The client's clock in the timeout tests: a day after the dates they ask for.
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private NbpCurrencyExchangeRateClient CreateSut(TimeSpan? timeout = null, FakeTimeProvider? clock = null)
    {
        var handler = new HttpClientHandler
        {
            CheckCertificateRevocationList = true,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        // A plain HttpClient: the base URL and timeout go to the client, the HttpClient isn't configured.
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        return new NbpCurrencyExchangeRateClient(httpClient, new NbpOptions { ApiUrl = _server.Urls[0], Timeout = timeout }, clock);
    }

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _server.Dispose();
    }
}
