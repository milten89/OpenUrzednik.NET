using OpenUrzednik.Http.DependencyInjection;
using OpenUrzednik.TestCommon;

namespace OpenUrzednik.Http.Tests.DependencyInjection;

// Shared helpers; tests are in one file per method.
public sealed partial class ResilienceRejectionHandlerTest
{
    private static HttpMessageInvoker CreateSut(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> inner)
        => new HttpMessageInvoker(new ResilienceRejectionHandler { InnerHandler = new DelegatingStubHttpMessageHandler(inner) }, disposeHandler: true);

    private static HttpRequestMessage CreateRequest() => new(HttpMethod.Get, "https://api.example.com/resource");

    // Returns the given task as is: unlike DelegatingStubHttpMessageHandler, it doesn't await, so it captures no context itself.
    private sealed class PendingHandler(Task<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => response;
    }
}
