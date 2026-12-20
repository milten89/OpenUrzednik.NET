using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// The knobs around SharpCompress's LZMA decode of the 7z archive: the archive file's read buffer and SharpCompress's
/// <c>ReaderOptions.BufferSize</c> (0 keeps SharpCompress's default). The decode alone, the cost that dominates a restore from the
/// <c>.7z</c>, so a gain here shows whether a tunable default (or an option) is worth it. One run per iteration.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class SevenZipTuningBenchmarks : DataBenchmark
{
    private long _decoded;

    [Params(4, 80, 1024)]
    public int FileBufferKiB { get; set; }

    [Params(0, 256, 1024)]
    public int ReaderBufferKiB { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (!Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeRun() => _decoded = 0;

    [Benchmark]
    public void DecompressOnly() => _decoded = ArchiveReading.DecompressOnly(Data.ArchivePath, FileBufferKiB * 1024, ReaderBufferKiB * 1024);

    [IterationCleanup]
    public void AfterRun()
        => Verifier.Expect(_decoded == DataSet.SizeOf(Data.JsonPath) + DataSet.SizeOf(Data.ChecksumPath), "the archive decoded to another length");

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), 0, Math.Max(0, DataSet.SizeOf(data.ArchivePath)));
}
