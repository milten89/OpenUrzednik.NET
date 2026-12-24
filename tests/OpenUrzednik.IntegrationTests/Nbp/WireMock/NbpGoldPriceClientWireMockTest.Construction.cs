using OpenUrzednik.Nbp;

using Shouldly;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

// ADR-0026: the one-line constructor, and one HttpClient shared by clients with different base URLs.
public sealed partial class NbpGoldPriceClientWireMockTest
{
    private HttpClient CreatePlainHttpClient()
    {
        var httpClient = new HttpClient(new HttpClientHandler
        {
            CheckCertificateRevocationList = true,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        });
        _httpClients.Add(httpClient);
        return httpClient;
    }

    private void GivenGoldPrice(string path)
        => _server.GivenFixture(path, "gold-latest.json");

    [Fact]
    public async Task GetLatestAsync_OneLineConstructorWithHttpClientBaseAddress_CallsBaseAddress()
    {
        // Arrange
        GivenGoldPrice("/nbp/cenyzlota");
        using var httpClient = CreatePlainHttpClient();
        httpClient.BaseAddress = new Uri($"{_server.Urls[0]}/nbp");

        // Act
        var result = await new NbpGoldPriceClient(httpClient).GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _server.LogEntries.ShouldContain(e => e.RequestMessage!.Path == "/nbp/cenyzlota");
    }

    [Fact]
    public async Task GetLatestAsync_SharedHttpClientWithDifferentApiUrls_EachClientCallsItsOwnBaseUrl()
    {
        // Arrange
        GivenGoldPrice("/first/cenyzlota");
        GivenGoldPrice("/second/cenyzlota");
        using var httpClient = CreatePlainHttpClient();
        var first = new NbpGoldPriceClient(httpClient, new NbpOptions { ApiUrl = $"{_server.Urls[0]}/first" });
        var second = new NbpGoldPriceClient(httpClient, new NbpOptions { ApiUrl = $"{_server.Urls[0]}/second" });

        // Act
        var firstResult = await first.GetLatestAsync(TestContext.Current.CancellationToken);
        var secondResult = await second.GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        firstResult.IsSuccess.ShouldBeTrue();
        secondResult.IsSuccess.ShouldBeTrue();
        _server.LogEntries.ShouldContain(e => e.RequestMessage!.Path == "/first/cenyzlota");
        _server.LogEntries.ShouldContain(e => e.RequestMessage!.Path == "/second/cenyzlota");
        httpClient.BaseAddress.ShouldBeNull();
    }
}
