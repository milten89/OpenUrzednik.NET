using System.Net;
using System.Net.Mime;
using System.Text;

using NSubstitute;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.Nbp.Common;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.Nbp.Tests.Common;

// Shared helpers; tests are in one file per method.
public sealed partial class NbpRequestPipelineTest : IDisposable
{
    private static readonly NbpJsonContext JsonContext = new();

    private readonly List<HttpClient> _httpClients = [];

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
    }

    private NbpRequestPipeline CreateSut(HttpResponseMessage response, out SentRequest handler)
    {
        var stub = new StubHttpMessageHandler(response);
        handler = stub.Sent;
        var httpClient = new HttpClient(stub);
        _httpClients.Add(httpClient);
        var telemetry = new ClientTelemetry();
        return new NbpRequestPipeline(NbpConnection.Create(httpClient, null, telemetry, TimeProvider.System), telemetry);
    }

    // The response arrives asynchronously, so the pipeline's awaits suspend (see CountingSynchronizationContext).
    private NbpRequestPipeline CreateAsyncSut(string body)
    {
        var httpClient = new HttpClient(new AsyncStubHttpMessageHandler(() => Json(body)));
        _httpClients.Add(httpClient);
        var telemetry = new ClientTelemetry();
        return new NbpRequestPipeline(NbpConnection.Create(httpClient, null, telemetry, TimeProvider.System), telemetry);
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json) };

    private static IOpenUrzednikSpan CreateRecordingSpan()
    {
        var span = Substitute.For<IOpenUrzednikSpan>();
        span.IsRecording.Returns(true);
        return span;
    }
}
