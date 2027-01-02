#if NET
using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// <c>DateOnly</c> overloads of the dated methods of the flat-file download client, verifier and refresher, on .NET 10 and later
/// (ADR-0027). They call the <see cref="DateTime"/> methods, which every target has, so the types are the same in every build.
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

    /// <inheritdoc cref="IWhiteListFlatFileVerifier.CheckNipBankAccountAsync(string, string, DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="verifier"/>, <paramref name="nip"/> or <paramref name="bankAccount"/> is
    /// <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipBankAccountAsync(this IWhiteListFlatFileVerifier verifier, string nip, string bankAccount, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifier);

        return verifier.CheckNipBankAccountAsync(nip, bankAccount, date.ToPublicDate(), cancellationToken);
    }

    /// <inheritdoc cref="IWhiteListFlatFileVerifier.CheckNipAsync(string, DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="verifier"/> or <paramref name="nip"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileCheckResult>> CheckNipAsync(this IWhiteListFlatFileVerifier verifier, string nip, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifier);

        return verifier.CheckNipAsync(nip, date.ToPublicDate(), cancellationToken);
    }

    /// <inheritdoc cref="IWhiteListFlatFileRefresher.RefreshAsync(DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="refresher"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RefreshAsync(this IWhiteListFlatFileRefresher refresher, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refresher);

        return refresher.RefreshAsync(date.ToPublicDate(), cancellationToken);
    }

    /// <inheritdoc cref="IWhiteListFlatFileRefresher.RestoreAsync(DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="refresher"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RestoreAsync(this IWhiteListFlatFileRefresher refresher, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refresher);

        return refresher.RestoreAsync(date.ToPublicDate(), cancellationToken);
    }

    /// <inheritdoc cref="IWhiteListFlatFileRefresher.RepairAsync(DateTime, CancellationToken)"/>
    /// <exception cref="ArgumentNullException"><paramref name="refresher"/> is <see langword="null"/>.</exception>
    public static Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>> RepairAsync(this IWhiteListFlatFileRefresher refresher, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refresher);

        return refresher.RepairAsync(date.ToPublicDate(), cancellationToken);
    }
}
#endif
