namespace OpenUrzednik.Http.Infrastructure;

/// <summary>
/// What <see cref="RestRequestExecutor.DownloadAsync(string, Stream, long, int, CancellationToken)"/> copied: the number of bytes, and
/// the last response's validators, which a later conditional or ranged request of the same resource can use.
/// </summary>
internal readonly struct RestDownload
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RestDownload"/> struct.
    /// </summary>
    /// <param name="length">The number of bytes copied to the destination.</param>
    /// <param name="eTag">The response's <c>ETag</c> header as sent (quotes and a <c>W/</c> prefix included), if any.</param>
    /// <param name="lastModified">The response's <c>Last-Modified</c> header, if any.</param>
    /// <param name="acceptsRanges">Whether the response's <c>Accept-Ranges</c> header lists <c>bytes</c>.</param>
    internal RestDownload(long length, string? eTag, DateTimeOffset? lastModified, bool acceptsRanges)
    {
        Length = length;
        ETag = eTag;
        LastModified = lastModified;
        AcceptsRanges = acceptsRanges;
    }

    /// <summary>Gets the number of bytes copied to the destination.</summary>
    public long Length { get; }

    /// <summary>Gets the response's <c>ETag</c> header as sent (quotes and a <c>W/</c> prefix included); <see langword="null"/> when there was none.</summary>
    public string? ETag { get; }

    /// <summary>Gets the response's <c>Last-Modified</c> header; <see langword="null"/> when there was none.</summary>
    public DateTimeOffset? LastModified { get; }

    /// <summary>Gets whether the response's <c>Accept-Ranges</c> header lists <c>bytes</c>, so a broken download could be resumed with <c>Range</c>.</summary>
    public bool AcceptsRanges { get; }
}
