using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// <c>WhiteListFlatFileHashReader</c> (#448): the whole active list read sequentially, by batch (1, 64, 4096 hashes per call) and by
/// the reader's buffer (16, 64 = the default, 256 KiB). It should allocate only its buffer, never per read.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class HashReaderBenchmarks : DataBenchmark
{
    private DayFile? _day;
    private WhiteListFlatFileHash[] _batch = [];

    [Params(1, 64, 4096)]
    public int Batch { get; set; }

    [Params(16, 64, 256)]
    public int BufferKiB { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _day = DayFile.Open(Data.BinaryPath);
        _batch = new WhiteListFlatFileHash[Batch];
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark]
    public async Task<long> ReadActiveList()
    {
        using var reader = _day!.OpenReader(WhiteListFlatFileList.Active, BufferKiB * 1024);
        long total = 0;
        int read;
        while ((read = await reader.ReadAsync(_batch).ConfigureAwait(false)) != 0)
            total += read;
        Verifier.Expect(total == Data.ActiveCount, "the reader returned another count");
        return total;
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(data.ActiveCount * WhiteListFlatFileHash.Size, data.ActiveCount, 0);
}
