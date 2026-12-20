using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// The 7z archive (#449), from the kept file: the package's streaming path (<c>ArchiveDecoder</c>, LZMA straight into the JSON
/// decoder and SHA-512), extracting the JSON to disk first and then decoding it, and SharpCompress's LZMA decode alone. One run per
/// iteration. Peak memory: the <c>end-to-end</c> scenario.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class SevenZipBenchmarks : DataBenchmark
{
    private string _output = "";
    private string _json = "";
    private OpenUrzednikResult<BinaryDayInfo> _result;
    private long _decoded;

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
    public void BeforeRun()
    {
        _output = NextWorkFile(".bin");
        _json = NextWorkFile(".json");
        _result = default;
        _decoded = 0;
    }

    [Benchmark(Baseline = true)]
    public async Task StreamIntoDecoder() => _result = await ArchiveReading.StreamAsync(Data.ArchivePath, _output, Data.Day).ConfigureAwait(false);

    [Benchmark]
    public async Task ExtractToDiskThenDecode()
        => _result = await ArchiveReading.ExtractThenDecodeAsync(Data.ArchivePath, _json, _output, Data.Day).ConfigureAwait(false);

    [Benchmark]
    public void DecompressOnly() => _decoded = ArchiveReading.DecompressOnly(Data.ArchivePath);

    [IterationCleanup]
    public void AfterRun()
    {
        if (_decoded > 0)
            Verifier.Expect(_decoded == DataSet.SizeOf(Data.JsonPath) + DataSet.SizeOf(Data.ChecksumPath), "the archive decoded to another length");
        else
            Verifier.CheckDay(_result, Data, "the archive path");
        Infrastructure.PathUtil.DeleteQuietly(_output);
        Infrastructure.PathUtil.DeleteQuietly(_json);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(Math.Max(0, DataSet.SizeOf(data.ArchivePath)), MethodName(benchmarkCase) == nameof(DecompressOnly) ? 0 : data.Hashes, Math.Max(0, DataSet.SizeOf(data.ArchivePath)));
}
