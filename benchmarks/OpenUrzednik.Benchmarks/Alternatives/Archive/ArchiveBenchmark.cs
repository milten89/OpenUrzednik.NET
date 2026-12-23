using BenchmarkDotNet.Attributes;

using OpenUrzednik.Benchmarks.Benchmarks;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Archive;

/// <summary>
/// The archive alternatives' shared setup (#464, steps 8 to 10): one 7z → day file per iteration, the output checked against the
/// data set's <c>day.bin</c> (the same bytes) after its iteration; a decode-only run checked by its length.
/// </summary>
public abstract class ArchiveBenchmark : DataBenchmark
{
    private byte[] _expected = [];
    private OpenUrzednikResult<BinaryDayInfo> _result;
    private long _decoded;

    private protected string Output { get; private set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (!Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");
        _expected = Verifier.Sha256Of(Data.BinaryPath);
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeRun()
    {
        Output = NextWorkFile(".bin");
        _result = default;
        _decoded = 0;
    }

    [IterationCleanup]
    public void AfterRun()
    {
        if (_decoded > 0)
        {
            Verifier.Expect(_decoded == DataSet.SizeOf(Data.JsonPath) + DataSet.SizeOf(Data.ChecksumPath), "the archive decoded to another length");
        }
        else
        {
            Verifier.CheckDay(_result, Data, "the archive path");
            Verifier.Expect(Verifier.Sha256Of(Output).AsSpan().SequenceEqual(_expected), "the archive path wrote other bytes than day.bin");
        }

        PathUtil.DeleteQuietly(Output);
    }

    private protected async Task Run(RefreshOptions options)
        => _result = await ArchiveRefresh.RunAsync(Data.ArchivePath, Output, Data.Day, options, Work).ConfigureAwait(false);

    private protected async Task RunPackage()
        => _result = await Components.ArchiveReading.StreamAsync(Data.ArchivePath, Output, Data.Day).ConfigureAwait(false);

    private protected async Task RunTask(Task<OpenUrzednikResult<BinaryDayInfo>> task) => _result = await task.ConfigureAwait(false);

    private protected void DecodeOnly(ArchiveSource source) => _decoded = ArchiveRefresh.DecompressOnly(Data.ArchivePath, source);

    private protected async Task DecodeOnlyAsync(ArchiveSource source)
        => _decoded = await ArchiveRefresh.DecompressOnlyAsync(Data.ArchivePath, source).ConfigureAwait(false);
}
