using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// <c>JsonDayDecoder</c> (#448): the day's JSON file to a binary day file, by read buffer (16, 64 = the default, 256 KiB). Its
/// allocations should stay about the same whatever the day's size (the buffers). One decode per iteration.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class JsonDecoderBenchmarks : DataBenchmark
{
    private string _output = "";
    private OpenUrzednikResult<BinaryDayInfo> _result;

    [Params(16, 64, 256)]
    public int BufferKiB { get; set; }

    [GlobalSetup]
    public void Setup() => OpenData();

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeDecode() => _output = NextWorkFile(".bin");

    [Benchmark]
    public async Task Decode()
    {
        using var json = new FileStream(Data.JsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        _result = await JsonDayDecoder.DecodeAsync(json, _output, Data.Day, new DecoderSettings { BufferLength = BufferKiB * 1024 }, CancellationToken.None)
            .ConfigureAwait(false);
    }

    [IterationCleanup]
    public void AfterDecode()
    {
        Verifier.CheckDay(_result, Data, "the JSON decoder");
        Infrastructure.PathUtil.DeleteQuietly(_output);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(DataSet.SizeOf(data.JsonPath), data.Hashes, 0);
}
