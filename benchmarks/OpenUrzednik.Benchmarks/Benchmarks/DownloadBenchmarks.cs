using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Http.Infrastructure;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// The download (#450) from a local server (never the ministry's host): the package's <c>RestRequestExecutor.DownloadAsync</c> against
/// a plain <see cref="HttpClient"/> copy with 16, 80 and 256 KiB buffers, each into a new work file. The payload is the data set's
/// <c>.7z</c> (the binary day file when there is none), served from memory.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class DownloadBenchmarks : DataBenchmark, IDisposable
{
    private LocalFileServer? _server;
    private HttpClient? _http;
    private RestRequestExecutor? _executor;
    private long _expectedLength;

    [Params(DownloadMethod.Executor, DownloadMethod.HttpClient16KiB, DownloadMethod.HttpClient80KiB, DownloadMethod.HttpClient256KiB)]
    public DownloadMethod Method { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        var payloadPath = Verifier.DownloadPayloadPath(Data);
        var payload = File.ReadAllBytes(payloadPath);
        _expectedLength = payload.Length;
        _server?.Dispose();
        _server = new LocalFileServer(payload);
        _http?.Dispose();
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        _executor = Downloads.CreateExecutor(_http, _server.BaseAddress);

        // Once with a kept file: the bytes must be the payload's.
        var check = NextWorkFile(".download");
        using (var file = new FileStream(check, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81_920, FileOptions.Asynchronous))
#pragma warning disable CA2025 // GetResult() blocks until the download task has finished, so it is done with the file before the using ends; the analyzer only knows await.
            Downloads.DownloadAsync(Method, _http, _executor, _server.PayloadAddress, file).GetAwaiter().GetResult();
#pragma warning restore CA2025
        Verifier.Expect(Verifier.Sha256Of(check).AsSpan().SequenceEqual(Verifier.Sha256Of(payloadPath)), Method + " downloaded other bytes");
        Infrastructure.PathUtil.DeleteQuietly(check);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        CloseData();
    }

    /// <summary>Disposes the <see cref="HttpClient"/> and the local server (idempotent); the global cleanup calls it.</summary>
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
        _server?.Dispose();
        _server = null;
    }

    [Benchmark]
    public async Task<long> Download()
    {
        using var file = Downloads.CreateWorkFile(NextWorkFile(".download"));
        var length = await Downloads.DownloadAsync(Method, _http!, _executor!, _server!.PayloadAddress, file).ConfigureAwait(false);
        Verifier.Expect(length == _expectedLength, "the download has another length");
        return length;
    }

    internal static BenchmarkVolume Volume(DataSet data)
    {
        var size = DataSet.SizeOf(Verifier.DownloadPayloadPath(data));
        return new BenchmarkVolume(size, 0, size);
    }
}
