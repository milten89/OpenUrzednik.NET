using System.Diagnostics.CodeAnalysis;
using System.Net;

using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.MF.WhiteList.Common;

/// <summary>
/// The body of a response of which the first bytes were already read from the network stream: serves those bytes, then the rest of the
/// stream. It replaces the original content of <see cref="WhiteListErrorMapping.ReadCodeAsync"/> for a body over the limit, so the error
/// mapping reads it from the start. The stream and the original content are disposed with this content.
/// </summary>
internal sealed class WhiteListReplayContent : HttpContent
{
    private readonly byte[] _prefix;
    private readonly int _prefixLength;
    private readonly Stream _rest;
    private readonly HttpContent _original;
    private bool _consumed;

    internal WhiteListReplayContent(byte[] prefix, int prefixLength, Stream rest, HttpContent original)
    {
        _prefix = prefix;
        _prefixLength = prefixLength;
        _rest = rest;
        _original = original;
        CopyHeaders(original, this);
    }

    /// <summary>Copies the content headers (<c>Content-Type</c> with its charset, <c>Content-Length</c> and the others) without validating them again.</summary>
    internal static void CopyHeaders(HttpContent from, HttpContent to)
    {
        foreach (var header in from.Headers)
            to.Headers.TryAddWithoutValidation(header.Key, header.Value);
    }

    protected override Task<Stream> CreateContentReadStreamAsync()
    {
        MarkConsumed();
        return Task.FromResult<Stream>(new PrefixedReadStream(_prefix, _prefixLength, _rest));
    }

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        MarkConsumed();
        using var source = new PrefixedReadStream(_prefix, _prefixLength, _rest);
        await source.CopyToAsync(stream).ConfigureAwait(false);
    }

    // Like network content, the body can be taken once: a second take would replay the prefix over a half-read stream.
    private void MarkConsumed()
    {
        if (_consumed)
            throw new InvalidOperationException("The body was already consumed and cannot be read again.");

        _consumed = true;
    }

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The content owns the rest of the body and the original content passed to its constructor: WhiteListErrorMapping hands both over.")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rest.Dispose();
            _original.Dispose();
        }

        base.Dispose(disposing);
    }
}
