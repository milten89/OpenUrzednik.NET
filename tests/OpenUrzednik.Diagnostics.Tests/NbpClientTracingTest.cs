using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Mime;
using System.Text;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.Nbp;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Diagnostics.Tests;

// ADR-0025 confirmation: spans a real client starts reach an ActivityListener.
// End-to-end through NbpGoldPriceClient, so not split into one file per method.
public sealed class NbpClientTracingTest : IDisposable
{
    private readonly ActivityRecorder _recorder = new();

    public void Dispose() => _recorder.Dispose();

    private NbpGoldPriceClient CreateSut(HttpClient httpClient)
        => new(httpClient, null, null, new OpenUrzednikTelemetry { TraceSource = new ActivityTraceSource(_recorder.Source) });

    [Fact]
    public async Task GetLatestAsync_Success_RecordsOperationAndHttpActivities()
    {
        // Arrange
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"data":"2026-10-02","cena":517.55}]""", Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        using var httpClient = new HttpClient(new StubHttpMessageHandler(response));

        // Act
        var result = await CreateSut(httpClient).GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        _recorder.Stopped.Count.ShouldBe(2);
        var http = _recorder.Stopped[0];
        var operation = _recorder.Stopped[1];
        operation.OperationName.ShouldBe("nbp.gold.latest");
        operation.Status.ShouldBe(ActivityStatusCode.Unset);
        http.OperationName.ShouldBe("nbp.http.get");
        http.ParentSpanId.ShouldBe(operation.SpanId);
        http.GetTagItem("http.request.method").ShouldBe(HttpMethod.Get.Method);
        http.GetTagItem("server.address").ShouldBe("api.nbp.pl");
        http.GetTagItem("server.port").ShouldBe(443);
        http.GetTagItem("url.path").ShouldBe("/api/cenyzlota");
        http.GetTagItem("http.response.status_code").ShouldBe(200);
    }

    [Fact]
    public async Task GetLatestAsync_GatewayApiUrl_TagsGatewayAddress()
    {
        // Arrange
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"data":"2026-10-02","cena":517.55}]""", Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        using var httpClient = new HttpClient(new StubHttpMessageHandler(response));
        var sut = new NbpGoldPriceClient(httpClient, new NbpOptions { ApiUrl = "https://gateway.example.com:8443/nbp/" },
            null, new OpenUrzednikTelemetry { TraceSource = new ActivityTraceSource(_recorder.Source) });

        // Act
        var result = await sut.GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var http = _recorder.Stopped[0];
        http.GetTagItem("server.address").ShouldBe("gateway.example.com");
        http.GetTagItem("server.port").ShouldBe(8443);
        http.GetTagItem("url.path").ShouldBe("/nbp/cenyzlota");
    }

    [Fact]
    public async Task GetLatestAsync_ServiceUnavailable_MarksActivitiesAsErrors()
    {
        // Arrange
        using var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));

        // Act
        var result = await CreateSut(httpClient).GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        var http = _recorder.Stopped[0];
        var operation = _recorder.Stopped[1];
        http.Status.ShouldBe(ActivityStatusCode.Error);
        http.GetTagItem("http.response.status_code").ShouldBe(503);
        operation.Status.ShouldBe(ActivityStatusCode.Error);
        operation.GetTagItem("error.type").ShouldBe("serviceUnavailable");
        operation.Events.ShouldContain(e => e.Name == "error");
    }

    [Fact]
    public async Task GetLatestAsync_NoTraceSource_RecordsOnSharedNbpSourceOnDotNet()
    {
        // Arrange
        // Other tests may use the shared source at the same time, so only this test's trace is sampled and kept.
        // An explicit W3C context: on .NET Framework the root would otherwise get a hierarchical id, without a trace id.
        var rootContext = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        using var root = _recorder.Source.StartActivity("test.root", ActivityKind.Internal, rootContext)!;
        var stopped = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NbpTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> options)
                => options.Parent.TraceId == root.TraceId ? ActivitySamplingResult.AllDataAndRecorded : ActivitySamplingResult.None,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == root.TraceId)
                    stopped.Enqueue(activity);
            },
        };
        ActivitySource.AddActivityListener(listener);
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"data":"2026-10-02","cena":517.55}]""", Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        using var httpClient = new HttpClient(new StubHttpMessageHandler(response));

        // Act
        var result = await new NbpGoldPriceClient(httpClient).GetLatestAsync(TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
#if NET
        stopped.Select(a => a.OperationName).ShouldBe(["nbp.http.get", "nbp.gold.latest"]);
        stopped.First().Source.ShouldBeSameAs(ActivityTraceSource.GetShared(NbpTelemetry.SourceName).Source);
#else
        // netstandard2.0 has no fallback: without a trace source the client records nothing.
        stopped.ShouldBeEmpty();
#endif
    }
}
