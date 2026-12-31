using System.Globalization;
using System.Net;
using System.Net.Mime;

using Shouldly;

using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace OpenUrzednik.IntegrationTests.Nbp.WireMock;

/// <summary>
/// Stubs and assertions shared by the NBP WireMock tests. Bodies come from <see cref="NbpFixtures"/>.
/// </summary>
internal static class NbpWireMockServerExtensions
{
    private const string PlainTextUtf8 = "text/plain; charset=utf-8";

    public static void GivenJson(this WireMockServer server, string path, string body)
        => server.Given(Request.Create().WithPath(path).UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(HttpStatusCode.OK)
                .WithHeader("Content-Type", MediaTypeNames.Application.Json)
                .WithBody(body));

    public static void GivenFixture(this WireMockServer server, string path, string fixture)
        => server.GivenJson(path, NbpFixtures.Load(fixture));

    /// <summary>NBP sends error messages as plain text, e.g. <c>404 NotFound - Not Found - Brak danych</c>.</summary>
    public static void GivenError(this WireMockServer server, string path, HttpStatusCode statusCode, string? fixture = null)
    {
        var response = Response.Create().WithStatusCode(statusCode);
        if (fixture is not null)
            response = response.WithHeader("Content-Type", PlainTextUtf8).WithBody(NbpFixtures.Load(fixture));

        server.Given(Request.Create().WithPath(path).UsingGet()).RespondWith(response);
    }

    public static void GivenRetryAfter(this WireMockServer server, string path, string retryAfter)
        => server.Given(Request.Create().WithPath(path).UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(HttpStatusCode.TooManyRequests)
                .WithHeader("Retry-After", retryAfter));

    /// <summary>The date as the NBP API writes it in paths, independent of the current culture.</summary>
    public static string ToIso(this DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static void ShouldHaveReceivedGet(this WireMockServer server, string path)
    {
        // Locals: an expression tree can't hold the .NET Framework polyfill's extension property (CS9296).
        var get = HttpMethod.Get.Method;
        var json = MediaTypeNames.Application.Json;
        server.LogEntries.ShouldContain(e =>
            e.RequestMessage!.Method == get &&
            e.RequestMessage.Path == path &&
            e.RequestMessage.Headers!["Accept"].Contains(json));
    }
}
