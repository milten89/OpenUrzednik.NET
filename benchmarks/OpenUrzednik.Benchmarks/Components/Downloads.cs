using OpenUrzednik.Http.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Components;

/// <summary>
/// The download paths of #450, both into a new work file opened as the package opens its own (asynchronous, an 80 KiB buffer, deleted
/// on close): the shared HTTP layer's <c>RestRequestExecutor.DownloadAsync</c> (an
/// 80 KiB pooled buffer) and a plain <see cref="HttpClient"/> copy with a buffer of the caller's size.
/// </summary>
public enum DownloadMethod
{
    /// <summary>The package's path: <c>RestRequestExecutor.DownloadAsync</c>.</summary>
    Executor,

    /// <summary><c>HttpClient.GetAsync</c> (headers read) and <c>CopyToAsync</c> with a 16 KiB buffer.</summary>
    HttpClient16KiB,

    /// <summary>The same with an 80 KiB buffer (the executor's).</summary>
    HttpClient80KiB,

    /// <summary>The same with a 256 KiB buffer.</summary>
    HttpClient256KiB,
}

internal static class Downloads
{
    internal static RestRequestExecutor CreateExecutor(HttpClient httpClient, Uri baseAddress)
        => new(httpClient, baseAddress, new RestProviderProfile("benchmark", "Benchmark download"), TimeSpan.FromMinutes(30));

    /// <summary>A new work file, as the package's download client creates its archive file.</summary>
    internal static FileStream CreateWorkFile(string path)
        => new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, WhiteListFlatFileDownloadClient.WorkFileBufferSize, FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    /// <summary>Downloads the payload into <paramref name="destination"/>; returns the bytes written.</summary>
    internal static async Task<long> DownloadAsync(DownloadMethod method, HttpClient httpClient, RestRequestExecutor executor, Uri payload, Stream destination)
    {
        if (method == DownloadMethod.Executor)
        {
            var result = await executor.DownloadAsync(LocalFileServer.PayloadName, destination, FlatFileLimits.MaxArchiveLength, cancellationToken: CancellationToken.None).ConfigureAwait(false);
            if (result.IsFailure)
                throw new InvalidOperationException("The executor's download failed: " + result.Errors[0].Message);
            return result.Value.Length;
        }

        var bufferSize = method switch
        {
            DownloadMethod.HttpClient16KiB => 16 * 1024,
            DownloadMethod.HttpClient80KiB => 80 * 1024,
            _ => 256 * 1024,
        };
        using var response = await httpClient.GetAsync(payload, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var start = destination.Position;
        await body.CopyToAsync(destination, bufferSize).ConfigureAwait(false);
        return destination.Position - start;
    }
}
