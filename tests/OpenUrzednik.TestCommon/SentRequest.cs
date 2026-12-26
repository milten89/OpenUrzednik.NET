namespace OpenUrzednik.TestCommon;

/// <summary>The request a <see cref="StubHttpMessageHandler"/> was sent. Not disposable: the HttpClient owns the handler, so a test
/// helper hands this out rather than the handler itself.</summary>
public sealed class SentRequest
{
    public HttpRequestMessage? Request { get; internal set; }
}
