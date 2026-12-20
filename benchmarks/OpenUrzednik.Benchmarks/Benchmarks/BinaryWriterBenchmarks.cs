using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>
/// <c>BinaryDayWriter</c> (#448): both lists from memory to a binary day file, the active list first (in place) against the exempt
/// list first (a side file copied on completion), by batch size. The global setup writes once and compares the file with the data
/// set's.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class BinaryWriterBenchmarks : DataBenchmark
{
    private DayFile? _day;
    private byte[] _active = [];
    private byte[] _exempt = [];
    private string _output = "";
    private BinaryDayInfo? _info;

    [Params(false, true)]
    public bool ExemptFirst { get; set; }

    [Params(64, 1024, 16384)]
    public int BatchHashes { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _day = DayFile.Open(Data.BinaryPath);
        _active = _day.ReadListBytes(WhiteListFlatFileList.Active);
        _exempt = _day.ReadListBytes(WhiteListFlatFileList.Exempt);
        var check = NextWorkFile(".bin");
        DayWriting.WriteAsync(check, _active, _exempt, ExemptFirst, BatchHashes, _day).GetAwaiter().GetResult();
        Verifier.CheckSameFile(Data.BinaryPath, check, "the written day file");
        Infrastructure.PathUtil.DeleteQuietly(check);
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeWrite() => _output = NextWorkFile(".bin");

    [Benchmark]
    public async Task Write() => _info = await DayWriting.WriteAsync(_output, _active, _exempt, ExemptFirst, BatchHashes, _day!).ConfigureAwait(false);

    [IterationCleanup]
    public void AfterWrite()
    {
        Verifier.Expect(_info is not null && _info.ActiveCount == Data.ActiveCount && _info.ExemptCount == Data.ExemptCount, "the writer returned other counts");
        Infrastructure.PathUtil.DeleteQuietly(_output);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, 0);
}
