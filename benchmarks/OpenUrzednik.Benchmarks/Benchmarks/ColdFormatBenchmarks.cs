using System.IO.Compression;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>The archive formats a cold-cache day can be kept in (#362, question 3).</summary>
public enum ColdFormat
{
    /// <summary>The ministry's <c>.7z</c>, restored with <c>OpenArchiveAsync</c> (copy, LZMA, JSON decode, SHA-512).</summary>
    SevenZip,

    /// <summary>The binary day file, restored with <c>OpenBinaryAsync</c> (copy, <c>BinaryDayValidator</c>).</summary>
    Binary,

    /// <summary>An idea: the binary day file under GZip, decompressed into <c>OpenBinaryAsync</c>.</summary>
    Gzip,

    /// <summary>An idea: the binary day file under Brotli (.NET only), decompressed into <c>OpenBinaryAsync</c>.</summary>
    Brotli,
}

/// <summary>
/// Question 3: restoring a day from the cold cache through the package's public restore paths, into a checked day in the work folder.
/// One restore per iteration: run it with <c>--job short</c> or <c>medium</c>. The day is checked and disposed after each iteration.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ColdFormatBenchmarks : DataBenchmark, IDisposable
{
    private HttpClient? _http;
    private WhiteListFlatFileDownloadClient? _client;
    private WhiteListFlatFileDay? _restored;

    [Params(ColdFormat.SevenZip, ColdFormat.Binary, ColdFormat.Gzip, ColdFormat.Brotli)]
    public ColdFormat Format { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (Format == ColdFormat.SevenZip && !Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");
#if !NET
        if (Format == ColdFormat.Brotli)
            throw new NotSupportedException("Brotli isn't on .NET Framework: this case runs on .NET only.");
#endif
        if (!File.Exists(SourcePath(Data, Format)))
            throw new NotSupportedException(SourcePath(Data, Format) + " is missing: run prepare again (on .NET for Brotli).");

        _http?.Dispose();
        _http = new HttpClient();
        _client = new WhiteListFlatFileDownloadClient(_http, new WhiteListFlatFileOptions { WorkDirectory = Work });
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
    public async Task Restore()
    {
        var client = _client!;
        var date = Data.Day.ToPublicDate();
        using var source = new FileStream(SourcePath(Data, Format), FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
        var result = Format switch
        {
            ColdFormat.SevenZip => await client.OpenArchiveAsync(date, source).ConfigureAwait(false),
            ColdFormat.Binary => await client.OpenBinaryAsync(date, source).ConfigureAwait(false),
            _ => await OpenCompressedAsync(client, date, source, Format).ConfigureAwait(false),
        };
        Verifier.Expect(result.IsSuccess, "the restore failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        _restored = result.Value;
    }

    [IterationCleanup]
    public void AfterRestore()
    {
        if (_restored is null)
            return;
        Verifier.CheckDay(_restored, Data, "the restore");
        _restored.Dispose();
        _restored = null;
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var size = DataSet.SizeOf(SourcePath(data, Parameter<ColdFormat>(benchmarkCase, nameof(Format))));
        return new BenchmarkVolume(size > 0 ? size : 0, data.Hashes, size > 0 ? size : 0);
    }

    private static string SourcePath(DataSet data, ColdFormat format) => format switch
    {
        ColdFormat.SevenZip => data.ArchivePath,
        ColdFormat.Binary => data.BinaryPath,
        ColdFormat.Gzip => data.GzipPath,
        _ => data.BrotliPath,
    };

    private static async Task<Core.OpenUrzednikResult<WhiteListFlatFileDay>> OpenCompressedAsync(WhiteListFlatFileDownloadClient client, DateTime date, Stream source, ColdFormat format)
    {
#if NET
        using Stream decompressed = format == ColdFormat.Gzip
            ? new GZipStream(source, CompressionMode.Decompress, leaveOpen: true)
            : new BrotliStream(source, CompressionMode.Decompress, leaveOpen: true);
#else
        using Stream decompressed = format == ColdFormat.Gzip
            ? new GZipStream(source, CompressionMode.Decompress, leaveOpen: true)
            : throw new NotSupportedException("Brotli isn't on .NET Framework: this case runs on .NET only.");
#endif
        return await client.OpenBinaryAsync(date, decompressed).ConfigureAwait(false);
    }
}
