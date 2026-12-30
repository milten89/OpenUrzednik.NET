using System.Globalization;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// Sends the request for the day's archive (<c>…/yyyyMMdd.7z</c>, whatever the host) to the local <c>LocalFileServer</c> and refuses every
/// other request, so a prepare in the library comparison (#465) never reaches the ministry's host and the network stays out of the
/// numbers. Both sides keep their default download address (the package's <c>DownloadUrl</c> must be <c>https</c>), and both go through
/// the same loopback server.
/// </summary>
internal sealed class LoopbackHandler : DelegatingHandler
{
    private readonly Uri? _payload;
    private readonly string _archivePath;

    /// <param name="payload">The server's address of the archive, or null to refuse every request (a client that must not download).</param>
    /// <param name="day">The data set's day, whose archive the clients ask for.</param>
    internal LoopbackHandler(Uri? payload, DateOnly day)
    {
        // DelegatingHandler disposes its inner handler.
        InnerHandler = new HttpClientHandler();
        _payload = payload;
        _archivePath = "/" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".7z";
    }

    /// <summary>
    /// An <see cref="HttpClient"/> over a new handler that serves the day's archive from <paramref name="payload"/> (null: refuses every
    /// request), without a timeout of its own, as the other library asks of the client it's given; the package's download client has its
    /// own deadline.
    /// </summary>
    internal static HttpClient CreateClient(Uri? payload, DateOnly day)
    {
        var handler = new LoopbackHandler(payload, day);
        return new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        if (_payload is null || uri is null || !uri.AbsolutePath.EndsWith(_archivePath, StringComparison.Ordinal))
            throw new InvalidOperationException($"The comparison serves only the day's archive from the local server, not {uri}.");

        request.RequestUri = _payload;
        return base.SendAsync(request, cancellationToken);
    }
}
