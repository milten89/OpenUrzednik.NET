using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>
/// #464, step 8: where the JSON's SHA-512 (against the archive's <c>.sha512sum</c>) is computed, on the package's decoder chain
/// (SharpCompress's archive API, <c>JsonDayDecoder</c> with 64 KiB). <c>Baseline</c> is the package's <c>ArchiveDecoder</c>
/// (<c>HashingReadStream</c> inline); then the prototype inline, the JSON extracted to a work file and hashed in a separate pass,
/// the decode behind a bounded pipeline (8 × 1 MiB) with the hash inline or on its own thread from the pipeline's buffers, and no hash
/// (the lower bound). One 7z → day file per iteration.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ArchiveChecksumAlternatives : ArchiveBenchmark
{
    [Benchmark(Baseline = true)]
    public Task Baseline() => RunPackage();

    [Benchmark]
    public Task Inline() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Inline));

    [Benchmark]
    public Task SeparatePass() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.SeparatePass));

    [Benchmark]
    public Task PipelinedInline() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Inline, Pipelined: true));

    [Benchmark]
    public Task PipelinedThread() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.Thread, Pipelined: true));

    [Benchmark]
    public Task PipelinedNoChecksum() => Run(new RefreshOptions(ArchiveSource.SharpCompressArchive, ArchiveChecksum.None, Pipelined: true));

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), data.Hashes, Math.Max(0, DataSet.SizeOf(data.ArchivePath)));
}
