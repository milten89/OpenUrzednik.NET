using System.Diagnostics.CodeAnalysis;

namespace OpenUrzednik.TestCommon;

/// <summary>Answers every request with one response, or throws one exception. It owns the response unless constructed with
/// <c>leaveOpen: true</c>, which leaves the response to the caller: disposing the handler (through the HttpClient that owns it) disposes the response too, also when no request
/// was sent. The <c>leaveOpen</c> parameter is also how IDisposableAnalyzers, which can't see this assembly's code, learns that.</summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly HttpResponseMessage? _response;
    private readonly Exception? _exceptionToThrow;
    private readonly bool _leaveOpen;

    public HttpRequestMessage? Request => Sent.Request;

    /// <summary>What the handler was sent. Test helpers hand this out instead of the handler, which the HttpClient owns.</summary>
    public SentRequest Sent { get; } = new();

    public StubHttpMessageHandler(HttpResponseMessage response, bool leaveOpen = false)
    {
        _response = response;
        _leaveOpen = leaveOpen;
    }

    public StubHttpMessageHandler(Exception exceptionToThrow) => _exceptionToThrow = exceptionToThrow;


    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Sent.Request = request;
        return _exceptionToThrow is not null
            ? throw _exceptionToThrow
            : Task.FromResult(_response!);
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The handler owns the response passed to its constructor: the code under test may never send a request.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
            _response?.Dispose();
        base.Dispose(disposing);
    }
}
