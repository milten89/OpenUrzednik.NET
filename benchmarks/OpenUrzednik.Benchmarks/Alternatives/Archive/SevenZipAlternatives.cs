using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Prepare;

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>
/// #464, step 9, in two categories:
/// <list type="bullet">
/// <item><c>Refresh</c>: 7z → binary day file. <c>Baseline</c> is the package's <c>ArchiveDecoder</c>; then SharpCompress's
/// <c>LzmaStream</c> straight over the packed stream (no archive layer), 7-Zip's own decoder in a child process (a reference line,
/// needs 7-Zip), and the pipelined chain: LZMA on its own thread behind a bounded pipeline (8 × 1 MiB) with SHA-512 on another, and
/// with the scanner (SIMD hex) and a write-behind day file on top.</item>
/// <item><c>LzmaOnly</c>: the solid block decoded and dropped, the decoder's ceiling, by decoder, through <c>Read</c> and <c>ReadAsync</c>.</item>
/// </list>
/// The managed LZMA SDK decoders on nuget.org (<c>LZMA-SDK</c>, <c>7-Zip.LZMA.SDK</c>) decode LZMA, not the ministry's LZMA2, so they
/// aren't here.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class SevenZipAlternatives : ArchiveBenchmark
{
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Refresh")]
    public Task Baseline() => RunPackage();

    [Benchmark]
    [BenchmarkCategory("Refresh")]
    public Task RawLzma2() => Run(new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Inline));

    [Benchmark]
    [BenchmarkCategory("Refresh")]
    public Task NativeSevenZip()
    {
        RequireSevenZip();
        return Run(new RefreshOptions(ArchiveSource.NativeSevenZip, ArchiveChecksum.Inline));
    }

    [Benchmark]
    [BenchmarkCategory("Refresh")]
    public Task PipelinedArchive() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Thread, Pipelined: true));

    [Benchmark]
    [BenchmarkCategory("Refresh")]
    public Task PipelinedRaw() => Run(new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Thread, Pipelined: true));

    [Benchmark]
    [BenchmarkCategory("Refresh")]
    public Task PipelinedRawScannerWriteBehind()
        => Run(new RefreshOptions(ArchiveSource.SharpCompressRaw, ArchiveChecksum.Thread, Pipelined: true, DecoderBuffer: 256 * 1024, Scanner: true,
            WriteBehind: true, ArchiveBuffer: 1 << 20));

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("LzmaOnly")]
    public void DecodeArchiveApi() => DecodeOnly(ArchiveSource.SharpCompressArchive);

    [Benchmark]
    [BenchmarkCategory("LzmaOnly")]
    public void DecodeRawLzma2() => DecodeOnly(ArchiveSource.SharpCompressRaw);

    [Benchmark]
    [BenchmarkCategory("LzmaOnly")]
    public Task DecodeArchiveApiAsync() => DecodeOnlyAsync(ArchiveSource.SharpCompressArchive);

    // .NET only: on .NET Framework one dry run took 7,125 s and allocated 198 GB (20.12.2026).
    [Benchmark]
    [BenchmarkCategory("LzmaOnly")]
    [RunsOn(Runs.Net)]
    public Task DecodeRawLzma2Async() => DecodeOnlyAsync(ArchiveSource.SharpCompressRaw);

    [Benchmark]
    [BenchmarkCategory("LzmaOnly")]
    public void DecodeNative()
    {
        RequireSevenZip();
        DecodeOnly(ArchiveSource.NativeSevenZip);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), MethodName(benchmarkCase).StartsWith("Decode", StringComparison.Ordinal) ? 0 : data.Hashes,
            Math.Max(0, DataSet.SizeOf(data.ArchivePath)));

    // 7-Zip's cases need 7-Zip: without it they fail with that message rather than measure something else.
    private static void RequireSevenZip()
    {
        if (SevenZip.Find() is null)
            throw new NotSupportedException("7-Zip wasn't found (set OUN_BENCH_7Z or put 7z on PATH).");
    }
}
