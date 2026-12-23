using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Writer;

/// <summary>
/// #464, step 7: the binary day file written from memory in the decoder's batches (1,024 hashes, 64 KiB, about what a 256 KiB JSON
/// buffer gives), active list first. <c>Baseline</c> is the package's <see cref="BinaryDayWriter"/> (each batch one unbuffered write);
/// the prototypes (<see cref="CoalescingDayWriter"/>) copy the batches into 1 or 4 MiB blocks written at aligned offsets, with
/// preallocation and <c>RandomAccess</c> (.NET), or with write-through. One file per iteration, checked against <c>day.bin</c>.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class WriterAlternatives : DataBenchmark
{
    internal const int BatchHashes = 1024;

    private DayFile? _day;
    private byte[] _active = [];
    private byte[] _exempt = [];
    private string _output = "";
    private BinaryDayInfo? _info;
    private byte[] _expected = [];

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _day = DayFile.Open(Data.BinaryPath);
        _active = _day.ReadListBytes(WhiteListFlatFileList.Active);
        _exempt = _day.ReadListBytes(WhiteListFlatFileList.Exempt);
        _expected = Verifier.Sha256Of(Data.BinaryPath);
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeWrite() => _output = NextWorkFile(".bin");

    [Benchmark(Baseline = true)]
    public async Task Baseline()
        => _info = await DayWriting.WriteAsync(_output, _active, _exempt, exemptFirst: false, BatchHashes, _day!).ConfigureAwait(false);

    [Benchmark]
    public Task Coalesced1M() => Write(WriterMode.Coalesced, 1 << 20);

    [Benchmark]
    public Task Coalesced4M() => Write(WriterMode.Coalesced, 4 << 20);

    [Benchmark]
    [RunsOn(Runs.Net)]
    public Task Preallocated1M() => Write(WriterMode.Preallocated, 1 << 20);

    [Benchmark]
    public Task WriteThrough1M() => Write(WriterMode.WriteThrough, 1 << 20);

    [Benchmark]
    public Task WriteThrough4M() => Write(WriterMode.WriteThrough, 4 << 20);

    [IterationCleanup]
    public void AfterWrite()
    {
        Verifier.Expect(_info is not null && _info.ActiveCount == Data.ActiveCount && _info.ExemptCount == Data.ExemptCount, "the writer returned other counts");
        Verifier.Expect(Verifier.Sha256Of(_output).AsSpan().SequenceEqual(_expected), "the writer wrote other bytes than day.bin");
        PathUtil.DeleteQuietly(_output);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase) => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, 0);

    /// <summary>The prototype's whole write, as <c>verify</c> runs it too.</summary>
    internal static async Task<BinaryDayInfo> WriteAsync(string path, WriterMode mode, int blockLength, byte[] active, byte[] exempt, DayFile day, long jsonLength)
    {
        using var writer = new CoalescingDayWriter(path, mode, blockLength, CoalescingDayWriter.Preallocation(jsonLength));
        var batch = BatchHashes * WhiteListFlatFileHash.Size;
        writer.BeginActive();
        for (var offset = 0; offset < active.Length; offset += batch)
            await writer.WriteAsync(active, offset, Math.Min(batch, active.Length - offset)).ConfigureAwait(false);
        writer.BeginExempt();
        for (var offset = 0; offset < exempt.Length; offset += batch)
            await writer.WriteAsync(exempt, offset, Math.Min(batch, exempt.Length - offset)).ConfigureAwait(false);
        Verifier.Expect(writer.Active.IsSorted && writer.Exempt.IsSorted, "the prototype writer found a list out of order");
        return await writer.CompleteAsync(day.Header.Date, day.Header.TransformationCount, day.Masks).ConfigureAwait(false);
    }

    private async Task Write(WriterMode mode, int blockLength)
        => _info = await WriteAsync(_output, mode, blockLength, _active, _exempt, _day!, DataSet.SizeOf(Data.JsonPath)).ConfigureAwait(false);
}
