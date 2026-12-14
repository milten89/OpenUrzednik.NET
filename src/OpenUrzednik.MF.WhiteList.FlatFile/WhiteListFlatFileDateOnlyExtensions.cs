#if NET
using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>DateOnly</c> overloads of the flat-file download client's dated methods, on .NET 8 and later (ADR-0027). They call the
/// <see cref="DateTime"/> methods, which every target has, so the client is the same in every build.
/// </summary>
public static class WhiteListFlatFileDateOnlyExtensions
{
    /// <inheritdoc cref="WhiteListFlatFileDownloadClient.DownloadAsync(DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileDay>> DownloadAsync(this WhiteListFlatFileDownloadClient client, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.DownloadAsync(date.ToPublicDate(), cancellationToken);
    }

    /// <inheritdoc cref="WhiteListFlatFileDownloadClient.OpenArchiveAsync(DateTime, Stream, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="archive"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenArchiveAsync(this WhiteListFlatFileDownloadClient client, DateOnly date, Stream archive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.OpenArchiveAsync(date.ToPublicDate(), archive, cancellationToken);
    }

    /// <inheritdoc cref="WhiteListFlatFileDownloadClient.OpenBinaryAsync(DateTime, Stream, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> or <paramref name="file"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileDay>> OpenBinaryAsync(this WhiteListFlatFileDownloadClient client, DateOnly date, Stream file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.OpenBinaryAsync(date.ToPublicDate(), file, cancellationToken);
    }
}
#endif
