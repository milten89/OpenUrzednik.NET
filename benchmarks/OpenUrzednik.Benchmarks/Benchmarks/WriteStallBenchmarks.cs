using System.Diagnostics;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stalls;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>The day-file writes the stall diagnosis repeats (#548): the two that stalled most in the run of 27.12.2026 (#546).</summary>
public enum StallSource
{
    /// <summary><c>JsonDayDecoder</c> at its default buffer, as <c>JsonDecoderBenchmarks</c> with <c>BufferKiB=256</c>.</summary>
    JsonDecode,

    /// <summary><c>OpenBinaryAsync</c> from the binary day file, as <c>ColdFormatBenchmarks</c> with <c>Format=Binary</c>.</summary>
    BinaryRestore,
}

/// <summary>What the stall diagnosis changes around the write (#548); each mode tests one cause.</summary>
public enum StallMode
{
    /// <summary>As the package and the benchmarks do it: the flush to the disk inside the write, the file deleted after the iteration.</summary>
    Package,

    /// <summary>The restore's flush empties only the stream's buffer: the lazy writer writes the file later (the restore only).</summary>
    NoDiskFlush,

    /// <summary>The restore's work file opened with <see cref="FileOptions.WriteThrough"/>: each write goes to the device (the restore only).</summary>
    WriteThrough,

    /// <summary>No file is deleted until the launch ends: no delete (and no trim of its clusters) between the writes.</summary>
    KeepFiles,

    /// <summary>The disk gets 5 s with nothing from the benchmark after each iteration, outside the measured time.</summary>
    Cooldown,
}

/// <summary>
/// #548: the multi-second stalls of the benchmarks that write the day file. Each case repeats one write of <see cref="StallSource"/>
/// with one change of <see cref="StallMode"/>, and logs every iteration to a CSV (<see cref="StallLog"/>: the write's phases, the
/// untimed delete and cooldown, Defender's engine, the disks, the file cache and the processors), which <c>benchmarks/stalls.py</c>
/// summarizes. <c>OUN_BENCH_STALL_DIR</c> moves the written files to another folder (another volume, a Dev Drive, a folder Defender
/// skips; the logs' case names then end with <c>-StallDir</c>). One write per iteration: run it with <c>--job medium</c> (benchmarks/README.md, "Write stalls").
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class WriteStallBenchmarks : DataBenchmark, IDisposable
{
    /// <summary>A folder for the written files instead of the class's work folder; a subfolder of it is made and emptied.</summary>
    internal const string DirectoryVariable = "OUN_BENCH_STALL_DIR";

    private const int CooldownMilliseconds = 5_000;

    // KeepFiles stops before the written files leave less than this free on their volume.
    private const long FreeSpaceReserve = 10_000_000_000;

    private readonly WriteTimeline _timeline = new();
    private readonly List<string> _keptFiles = [];
    private readonly List<WhiteListFlatFileDay> _keptDays = [];
    private HttpClient? _http;
    private WhiteListFlatFileDownloadClient? _client;
    private DecoderSettings _settings = new();
    private StallLog? _log;
    private string _directory = "";
    private string _output = "";
    private OpenUrzednikResult<BinaryDayInfo> _decoded;
    private WhiteListFlatFileDay? _restored;

    [Params(StallSource.JsonDecode, StallSource.BinaryRestore)]
    public StallSource Source { get; set; }

    [Params(StallMode.Package, StallMode.NoDiskFlush, StallMode.WriteThrough, StallMode.KeepFiles, StallMode.Cooldown)]
    public StallMode Mode { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        if (!IsRunnable(Source, Mode))
            throw new NotSupportedException("The JSON decoder flushes its file itself: " + Mode + " runs with the restore only.");

        _directory = Work;
        var caseName = Source + "-" + Mode;
        if (Environment.GetEnvironmentVariable(DirectoryVariable) is { Length: > 0 } configured)
        {
            _directory = Path.Join(configured, "oun-bench-stalls");
            Directory.CreateDirectory(_directory);
            PathUtil.EmptyDirectory(_directory);
            caseName += "-StallDir";
        }

        var timeline = _timeline;
        _settings = new DecoderSettings { WrapFile = file => new TimedWriteStream(file, timeline) };
        if (Source == StallSource.BinaryRestore)
        {
            var flushToDisk = Mode != StallMode.NoDiskFlush;
            var writeThrough = Mode == StallMode.WriteThrough ? FileOptions.WriteThrough : FileOptions.None;
            _http?.Dispose();
            _http = new HttpClient();
            _client = new WhiteListFlatFileDownloadClient(_http, new WhiteListFlatFileOptions { WorkDirectory = _directory })
            {
                CreateWorkFileStream = (path, options) => new TimedWorkFile(path, options | writeThrough, timeline, flushToDisk),
            };
        }

        _log?.Dispose();
        _log = StallLog.Open(caseName, _directory);
        Console.WriteLine("// Write-stall log: " + _log.FilePath);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        if (!string.Equals(_directory, Work, StringComparison.Ordinal))
            PathUtil.EmptyDirectory(_directory);
        CloseData();
    }

    /// <summary>Disposes what the class owns, deleting the kept files (idempotent); the global cleanup calls it.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    [IterationSetup]
    public void BeforeWrite()
    {
        if (Mode == StallMode.KeepFiles)
            EnsureFreeSpace();
        if (Source == StallSource.JsonDecode)
            _output = Path.Join(_directory, "stall-" + Guid.NewGuid().ToString("N") + ".bin");
        _timeline.Clear();
        _log!.BeforeWrite();
    }

    [Benchmark]
    public async Task Write()
    {
        _timeline.Start();
        if (Source == StallSource.JsonDecode)
        {
            using var json = new FileStream(Data.JsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            _decoded = await JsonDayDecoder.DecodeAsync(json, _output, Data.Day, _settings, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            using var source = new FileStream(Data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
            var result = await _client!.OpenBinaryAsync(Data.Day.ToPublicDate(), source).ConfigureAwait(false);
            Verifier.Expect(result.IsSuccess, "the restore failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
            _restored = result.Value;
        }

        _timeline.End();
    }

    [IterationCleanup]
    public void AfterWrite()
    {
        _log!.AfterWrite();
        // BenchmarkDotNet's first iteration setup and cleanup run without the benchmark.
        if (!_timeline.Ran)
            return;

        var checkStart = Stopwatch.GetTimestamp();
        if (Source == StallSource.JsonDecode)
            Verifier.CheckDay(_decoded, Data, "the JSON decoder");
        else
            Verifier.CheckDay(_restored!, Data, "the restore");

        var deleteStart = Stopwatch.GetTimestamp();
        if (Mode == StallMode.KeepFiles)
            KeepOutput();
        else
            DeleteOutput();

        var cooldownStart = Stopwatch.GetTimestamp();
        if (Mode == StallMode.Cooldown)
            Thread.Sleep(CooldownMilliseconds);

        var end = Stopwatch.GetTimestamp();
        _log.Write(_timeline.Phases(), Milliseconds(deleteStart - checkStart), Milliseconds(cooldownStart - deleteStart), Milliseconds(end - cooldownStart));
    }

    /// <summary>Whether a source runs with a mode: the JSON decoder's writer flushes and opens its file itself.</summary>
    internal static bool IsRunnable(StallSource source, StallMode mode)
        => source == StallSource.BinaryRestore || mode is not (StallMode.NoDiskFlush or StallMode.WriteThrough);

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
        => Parameter<StallSource>(benchmarkCase, nameof(Source)) == StallSource.JsonDecode
            ? JsonDecoderBenchmarks.Volume(data)
            : new BenchmarkVolume(DataSet.SizeOf(data.BinaryPath), data.Hashes, DataSet.SizeOf(data.BinaryPath));

    /// <summary>Disposes what the class owns.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        _http?.Dispose();
        _http = null;
        _restored?.Dispose();
        _restored = null;
        foreach (var day in _keptDays)
            day.Dispose();
        _keptDays.Clear();
        foreach (var file in _keptFiles)
            PathUtil.DeleteQuietly(file);
        _keptFiles.Clear();
        _log?.Dispose();
        _log = null;
    }

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    private void KeepOutput()
    {
        if (Source == StallSource.JsonDecode)
        {
            _keptFiles.Add(_output);
            return;
        }

        _keptDays.Add(_restored!);
        _restored = null;
    }

    private void DeleteOutput()
    {
        if (Source == StallSource.JsonDecode)
        {
            PathUtil.DeleteQuietly(_output);
            return;
        }

        _restored!.Dispose();
        _restored = null;
    }

    private void EnsureFreeSpace()
    {
        var size = DataSet.SizeOf(Data.BinaryPath);
        var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_directory))!).AvailableFreeSpace;
        if (free - size < FreeSpaceReserve)
        {
            throw new InvalidOperationException(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "KeepFiles stops: {0:N1} GB free on the volume of {1}, and it leaves 10 GB free. Run fewer iterations (--job medium keeps "
                + "about 26 files of {2:N0} MB per launch) or set {3} to a folder on a volume with more room.", free / 1e9, _directory, size / 1e6, DirectoryVariable));
        }
    }
}
