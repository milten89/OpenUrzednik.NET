namespace OpenUrzednik.Http.Infrastructure;

internal static class HttpContentStream
{
    /// <summary>
    /// <c>ReadAsStreamAsync</c> of a response body, bounded by the token on every target (on netstandard2.0 through the
    /// <c>HttpPolyfills</c> overload).
    /// </summary>
    /// <remarks>
    /// .NET Framework leaves <c>HttpResponseMessage.Content</c> null when there is no body: that reads as an empty stream. A polyfill
    /// can't hold this difference, because .NET has the method itself; the <c>#if</c> stays here, as in <see cref="HttpContentJson"/>.
    /// </remarks>
    internal static Task<Stream> ReadBodyStreamAsync(this HttpContent content, CancellationToken cancellationToken)
#if NET
        => content.ReadAsStreamAsync(cancellationToken);
#else
        => content is null
            ? Task.FromResult(Stream.Null)
            : content.ReadAsStreamAsync(cancellationToken);
#endif
}
