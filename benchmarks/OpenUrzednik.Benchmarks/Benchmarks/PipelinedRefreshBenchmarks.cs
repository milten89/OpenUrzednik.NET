using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>How the package decodes the <c>.7z</c> (#487).</summary>
public enum RefreshDecode
{
    /// <summary>The single stream (<c>DecodeMethod.SingleStream</c>, Balanced's default).</summary>
    SingleStream,

    /// <summary>
    /// The pipelined decode (<c>DecodeMethod.Pipelined</c>, Speed's default) with the JSON's SHA-512 on the calling flow. The name
    /// matches the run of 28.12.2026, which also measured the SHA-512 on a thread of its own, since removed (#487).
    /// </summary>
    PipelinedInline,
}

/// <summary>
/// #487: the package's refresh, <c>.7z</c> to a checked day file through <c>OpenArchiveAsync</c>, by decode path
/// (<see cref="Decode"/>). The pipelined case sets the client's internal <c>Pipeline</c> to the package's defaults, whatever the
/// machine's profile choice. One restore per iteration; the day is checked and disposed after each.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class PipelinedRefreshBenchmarks : DataBenchmark, IDisposable
{
    private HttpClient? _http;
    private WhiteListFlatFileDownloadClient? _client;
    private WhiteListFlatFileDay? _restored;

    [Params(RefreshDecode.SingleStream, RefreshDecode.PipelinedInline)]
    public RefreshDecode Decode { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (!Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");

        _http?.Dispose();
        _http = new HttpClient();
        _client = new WhiteListFlatFileDownloadClient(_http, new WhiteListFlatFileOptions { WorkDirectory = Work })
        {
            Pipeline = Decode == RefreshDecode.PipelinedInline ? new ArchivePipelineSettings() : null,
        };
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        CloseData();
    }

    /// <summary>Disposes the <see cref="HttpClient"/> (idempotent); the global cleanup calls it.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Disposes what the class owns.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        _http?.Dispose();
        _http = null;
        _restored?.Dispose();
        _restored = null;
    }

    [Benchmark]
    public async Task Refresh()
    {
        using var source = new FileStream(Data.ArchivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
        var result = await _client!.OpenArchiveAsync(Data.Day.ToPublicDate(), source).ConfigureAwait(false);
        Verifier.Expect(result.IsSuccess, "the refresh failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        _restored = result.Value;
    }

    [IterationCleanup]
    public void AfterRefresh()
    {
        if (_restored is null)
            return;
        Verifier.CheckDay(_restored, Data, "the refresh");
        _restored.Dispose();
        _restored = null;
    }

    internal static BenchmarkVolume Volume(DataSet data)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), data.Hashes, Math.Max(0, DataSet.SizeOf(data.ArchivePath)));
}
