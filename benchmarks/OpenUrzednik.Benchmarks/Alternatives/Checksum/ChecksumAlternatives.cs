using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Checksum;

/// <summary>
/// #464, step 6: the binary day file's full check, warm cache, in two categories:
/// <list type="bullet">
/// <item><c>Validate</c>: the checksum and every check. <c>Baseline</c> is the package's <c>BinaryDayValidator</c> (SHA-256, 256 KiB
/// buffer, unbuffered file); the prototypes (<see cref="DayValidators"/>, 1 MiB buffer) run SHA-256, SHA-512 or XXH128, one chunk at a
/// time or with the checksum and the checks on two threads while the next chunk is read.</item>
/// <item><c>Part</c>: one half of the work alone, the checksum without the checks and the checks without a checksum, to show which
/// one bounds the parallel version.</item>
/// </list>
/// Only SHA-256 is compared with the file's stored checksum (format v1); SHA-512 and XXH128 would need a format change.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class ChecksumAlternatives : DataBenchmark
{
    [GlobalSetup]
    public void Setup() => OpenData();

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Validate")]
    public async Task<long> Baseline()
    {
        using var file = new FileStream(Data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous);
        var result = await BinaryDayValidator.ValidateAsync(file, Data.Day, CancellationToken.None).ConfigureAwait(false);
        Verifier.Expect(result.IsSuccess, "the validator rejected the data set's day file");
        return result.Value.ActiveCount;
    }

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> Sha256Sequential() => Validate(DayChecksum.Sha256, check: true, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> Sha256Parallel() => Validate(DayChecksum.Sha256, check: true, parallel: true);

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> Sha512Sequential() => Validate(DayChecksum.Sha512, check: true, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> Sha512Parallel() => Validate(DayChecksum.Sha512, check: true, parallel: true);

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> XxHash128Sequential() => Validate(DayChecksum.XxHash128, check: true, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Validate")]
    public Task<long> XxHash128Parallel() => Validate(DayChecksum.XxHash128, check: true, parallel: true);

    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Part")]
    public Task<long> Sha256Only() => Validate(DayChecksum.Sha256, check: false, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Part")]
    public Task<long> Sha512Only() => Validate(DayChecksum.Sha512, check: false, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Part")]
    public Task<long> XxHash128Only() => Validate(DayChecksum.XxHash128, check: false, parallel: false);

    [Benchmark]
    [BenchmarkCategory("Part")]
    public Task<long> ChecksOnly() => Validate(DayChecksum.None, check: true, parallel: false);

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, DataSet.SizeOf(data.BinaryPath));

    private async Task<long> Validate(DayChecksum checksum, bool check, bool parallel)
    {
        var result = await DayValidators.RunAsync(Data.BinaryPath, checksum, check, parallel, DayValidators.DefaultBuffer).ConfigureAwait(false);
        Verifier.Expect(result.IsValid, "a prototype rejected the data set's day file");
        return result.Active.Count;
    }
}
