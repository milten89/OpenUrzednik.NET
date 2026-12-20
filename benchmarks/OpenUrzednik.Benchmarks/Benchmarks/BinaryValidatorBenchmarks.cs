using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// <c>BinaryDayValidator</c> (#448): the full check of a binary day file (SHA-256, order, both indexes, masks), warm cache, the cost
/// of restoring a day from the binary cold-cache format. The file opened unbuffered (1) or with the download client's 80 KiB buffer.
/// The cold cache is the <c>cold</c> scenario's.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class BinaryValidatorBenchmarks : DataBenchmark
{
    [Params(1, 81_920)]
    public int FileBuffer { get; set; }

    [GlobalSetup]
    public void Setup() => OpenData();

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark]
    public async Task<long> Validate()
    {
        using var file = new FileStream(Data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, FileBuffer, FileOptions.Asynchronous);
        var result = await BinaryDayValidator.ValidateAsync(file, Data.Day, CancellationToken.None).ConfigureAwait(false);
        Verifier.Expect(result.IsSuccess, "the validator rejected the data set's day file");
        return result.Value.ActiveCount;
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, DataSet.SizeOf(data.BinaryPath));
}
