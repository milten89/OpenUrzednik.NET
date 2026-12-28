using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Writer;

/// <summary>
/// #464, step 7, and #484: the binary day file written from memory in the decoder's batches (1,024 hashes, 64 KiB, about what a 256 KiB
/// JSON buffer gives), active list first. <c>Baseline</c> is the writer as it was (<see cref="SequentialDayWriter"/>: each batch one
/// unbuffered write); <c>Coalesced</c> is the package's <see cref="BinaryDayWriter"/>, which copies the batches into 1 MiB blocks
/// written at aligned offsets. One file per iteration, checked against <c>day.bin</c>. The report of #464's run
/// (<c>docs/benchmarks/2026-12-22-flat-file-alternatives</c>) also measured 4 MiB blocks, preallocation with <c>RandomAccess</c> and
/// write-through, which the prototype it ran isn't kept for.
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
        => _info = await WriteSequentialAsync(_output, _active, _exempt, _day!).ConfigureAwait(false);

    [Benchmark]
    public async Task Coalesced()
        => _info = await DayWriting.WriteAsync(_output, _active, _exempt, exemptFirst: false, BatchHashes, _day!).ConfigureAwait(false);

    [IterationCleanup]
    public void AfterWrite()
    {
        Verifier.Expect(_info is not null && _info.ActiveCount == Data.ActiveCount && _info.ExemptCount == Data.ExemptCount, "the writer returned other counts");
        Verifier.Expect(Verifier.Sha256Of(_output).AsSpan().SequenceEqual(_expected), "the writer wrote other bytes than day.bin");
        PathUtil.DeleteQuietly(_output);
    }

    internal static BenchmarkVolume Volume(DataSet data) => new(DataSet.SizeOf(data.BinaryPath), data.Hashes, 0);

    /// <summary>The baseline's whole write, as <c>verify</c> runs it too.</summary>
    internal static async Task<BinaryDayInfo> WriteSequentialAsync(string path, byte[] active, byte[] exempt, DayFile day)
    {
        using var writer = new SequentialDayWriter(path);
        var batch = BatchHashes * WhiteListFlatFileHash.Size;
        writer.BeginActive();
        for (var offset = 0; offset < active.Length; offset += batch)
            await writer.WriteAsync(active, offset, Math.Min(batch, active.Length - offset)).ConfigureAwait(false);
        writer.BeginExempt();
        for (var offset = 0; offset < exempt.Length; offset += batch)
            await writer.WriteAsync(exempt, offset, Math.Min(batch, exempt.Length - offset)).ConfigureAwait(false);
        Verifier.Expect(writer.Active.IsSorted && writer.Exempt.IsSorted, "the baseline writer found a list out of order");
        return await writer.CompleteAsync(day.Header.Date, day.Header.TransformationCount, day.Masks).ConfigureAwait(false);
    }
}
