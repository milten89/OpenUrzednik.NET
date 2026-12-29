using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// Creates the <see cref="RestRequestExecutor"/> the download client streams the daily archives with (ADR-0019, ADR-0027): the base
/// address is the directory of the archives, and the deadline covers the whole download.
/// </summary>
internal static class WhiteListFlatFileConnection
{
    /// <summary>The short name in span names (<c>mf_white_list_flat_file.http.get</c>) and the <c>{provider}</c> log property (ADR-0016).</summary>
    internal const string ProviderName = "mf_white_list_flat_file";

    /// <summary>The name that starts the error messages and the options' messages.</summary>
    internal const string DisplayName = "MF White List flat file";

    /// <summary>
    /// How many times a download resumes by default (<see cref="WhiteListFlatFileOptions.MaxDownloadResumes"/>, and the client without
    /// options): each resume is another request, which may count against the host's download limit (#457).
    /// </summary>
    internal const int DefaultMaxDownloadResumes = 3;

    /// <summary>
    /// Creates the executor: base address the options' <see cref="WhiteListFlatFileOptions.DownloadUrl"/>, then
    /// <see cref="HttpClient.BaseAddress"/>, then <see cref="WhiteListFlatFileOptions.DefaultDownloadUrl"/>; deadline the options'
    /// <see cref="WhiteListFlatFileOptions.Timeout"/>, or 30 minutes, never <see cref="HttpClient.Timeout"/> (ADR-0027). The profile's
    /// error mapping uses the client's clock.
    /// </summary>
    /// <exception cref="ArgumentException">The options' URL or the <see cref="HttpClient.BaseAddress"/> is invalid.</exception>
    internal static RestRequestExecutor Create(HttpClient httpClient, WhiteListFlatFileOptions? options, ClientTelemetry telemetry, TimeProvider timeProvider)
    {
        var baseAddress = RestOptions.ResolveBaseAddress(options?.DownloadUrl, httpClient, WhiteListFlatFileOptions.DefaultDownloadUrl,
            static (url, paramName) => RestOptions.ParseBaseUrl(url, DisplayName, paramName));

        var profile = new RestProviderProfile(ProviderName, DisplayName, context => WhiteListFlatFileErrorMapping.MapAsync(context, timeProvider));
        return new RestRequestExecutor(httpClient, baseAddress, profile, options?.Timeout ?? TimeSpan.FromMinutes(30), telemetry, timeProvider);
    }
}
