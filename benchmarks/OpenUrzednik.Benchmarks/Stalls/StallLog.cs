using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>
/// The per-iteration log of the write-stall diagnosis (#548): one CSV per benchmark process in
/// <c>artifacts/benchmarks/stalls/&lt;run&gt;/</c> of the repository, one row per timed write, written as it happens. The header lines
/// (<c>#</c>) name the case, the machine (<see cref="StallEnvironment"/>) and the idle pause before the first write; a row holds the
/// write's phases (<see cref="WritePhases"/>), the untimed work after it (the check, the delete, the cooldown), the free space, and the
/// system counters (<see cref="SystemCounters"/>) over the timed write and over the gap before it. <c>benchmarks/stalls.py</c>
/// summarizes the files of each run.
/// </summary>
internal sealed class StallLog : IDisposable
{
    private const string Header = "sequence,utc,total_ms,write_ms,flush_ms,before_close_ms,close_ms,after_close_ms,check_ms,delete_ms,cooldown_ms,"
        + "free_gb,defender_cpu_s,disk_write_mb,disk_write_latency_ms,disk_queue,dirty_start_mb,dirty_end_mb,cpu_busy_pct,cpu_perf_pct,"
        + "gap_defender_cpu_s,gap_disk_write_mb";

    private static readonly SystemCounter[] AllCounters =
    [
        SystemCounter.DefenderCpu, SystemCounter.DiskWrite, SystemCounter.DiskWriteLatency, SystemCounter.DiskQueue,
        SystemCounter.DirtyPages, SystemCounter.CpuBusy, SystemCounter.CpuPerformance,
    ];

    private readonly StreamWriter _writer;
    private readonly SystemCounters _counters;
    private readonly StringBuilder _row = new();
    private long _sampled;
    private int _sequence;
    private double _gapDefenderCpu;
    private double _gapDiskWrite;
    private double _dirtyStart;
    private double _freeGigabytes;
    private double _iterationSeconds;

    private StallLog(StreamWriter writer, SystemCounters counters, string path)
    {
        _writer = writer;
        _counters = counters;
        FilePath = path;
        _sampled = Stopwatch.GetTimestamp();
    }

    internal string FilePath { get; }

    /// <summary>
    /// Opens a new log of <paramref name="caseName"/> in run <paramref name="run"/>, whose files go to <paramref name="workDirectory"/>,
    /// and waits <paramref name="pauseSeconds"/> with nothing from the benchmark first, logging the disk writes and Defender's CPU of
    /// that pause.
    /// </summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The guards own the counters and the writer until Release hands them to the new log.")]
    internal static StallLog Open(string run, string caseName, string workDirectory, int pauseSeconds)
    {
        var root = PathUtil.FindRepositoryRoot(AppContext.BaseDirectory) ?? Directory.GetCurrentDirectory();
        var directory = Path.Join(root, "artifacts", "benchmarks", "stalls", run);
        Directory.CreateDirectory(directory);
#if NET
        var runtime = "net" + Environment.Version.Major.ToString(CultureInfo.InvariantCulture);
#else
        const string runtime = "netfx";
#endif
        var path = Path.Join(directory, string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2:yyyyMMdd-HHmmss}-{3}.csv",
            caseName, runtime, DateTime.UtcNow, ProcessId()));

        // The guards dispose both if the header fails; the log owns them once made.
        using var counters = new DisposeGuard<SystemCounters>(SystemCounters.Open(AllCounters));
        using var writer = new DisposeGuard<StreamWriter>(new StreamWriter(path, append: false, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" });
        writer.Value.WriteLine("# run: " + run);
        writer.Value.WriteLine("# case: " + caseName + ", " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
        writer.Value.WriteLine("# work directory: " + StallEnvironment.DisplayPath(workDirectory));
        foreach (var line in StallEnvironment.Describe(workDirectory))
            writer.Value.WriteLine("# " + line);
        writer.Value.WriteLine("# counters missing: " + (counters.Value.Missing.Count == 0 ? "none" : string.Join(" ", counters.Value.Missing)));
        var log = new StallLog(writer.Value, counters.Value, path);
        writer.Release();
        counters.Release();
        log.Pause(pauseSeconds);
        log._writer.WriteLine(Header);
        return log;
    }

    /// <summary>Samples the counters as a timed write starts: the values of the gap since the last write ended.</summary>
    internal void BeforeWrite(string workDirectory)
    {
        var seconds = Sample();
        _gapDefenderCpu = _counters.Value(SystemCounter.DefenderCpu) / 100 * seconds;
        _gapDiskWrite = _counters.Value(SystemCounter.DiskWrite) * seconds / 1e6;
        _dirtyStart = DirtyMegabytes();
        _freeGigabytes = StallEnvironment.FreeGigabytes(workDirectory);
    }

    /// <summary>Samples the counters as the timed write ended: its values.</summary>
    internal void AfterWrite() => _iterationSeconds = Sample();

    /// <summary>Writes the row of a timed write, with the untimed work after it.</summary>
    internal void Write(WritePhases phases, double checkMs, double deleteMs, double cooldownMs)
    {
        var seconds = _iterationSeconds;
        _row.Clear();
        _row.Append((++_sequence).ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        Append(phases.Total);
        Append(phases.Write);
        Append(phases.Flush);
        Append(phases.BeforeClose);
        Append(phases.Close);
        Append(phases.AfterClose);
        Append(checkMs);
        Append(deleteMs);
        Append(cooldownMs);
        Append(_freeGigabytes);
        Append(_counters.Value(SystemCounter.DefenderCpu) / 100 * seconds);
        Append(_counters.Value(SystemCounter.DiskWrite) * seconds / 1e6);
        Append(_counters.Value(SystemCounter.DiskWriteLatency) * 1000);
        Append(_counters.Value(SystemCounter.DiskQueue));
        Append(_dirtyStart);
        Append(DirtyMegabytes());
        Append(_counters.Value(SystemCounter.CpuBusy));
        Append(_counters.Value(SystemCounter.CpuPerformance));
        Append(_gapDefenderCpu);
        Append(_gapDiskWrite);
        _writer.WriteLine(_row.ToString());
    }

    public void Dispose()
    {
        _writer.Dispose();
        _counters.Dispose();
    }

    private static int ProcessId()
    {
#if NET
        return Environment.ProcessId;
#else
        using var process = Process.GetCurrentProcess();
        return process.Id;
#endif
    }

    // The launch starts after the previous case's writes: the pause lets the disk settle, and its line shows how much it still wrote.
    private void Pause(int seconds)
    {
        if (seconds <= 0)
        {
            _writer.WriteLine("# idle pause: none");
            return;
        }

        _ = Sample();
        Thread.Sleep(seconds * 1000);
        var elapsed = Sample();
        _writer.WriteLine(string.Format(CultureInfo.InvariantCulture, "# idle pause: {0} s; disk writes {1:0.#} MB, Defender CPU {2:0.##} s, dirty cache {3:0.#} MB at its end",
            seconds, _counters.Value(SystemCounter.DiskWrite) * elapsed / 1e6, _counters.Value(SystemCounter.DefenderCpu) / 100 * elapsed, DirtyMegabytes()));
    }

    // Seconds since the last sample.
    private double Sample()
    {
        _counters.Collect();
        var now = Stopwatch.GetTimestamp();
        var seconds = (now - _sampled) / (double)Stopwatch.Frequency;
        _sampled = now;
        return seconds;
    }

    private double DirtyMegabytes() => _counters.Value(SystemCounter.DirtyPages) * Environment.SystemPageSize / 1e6;

    private void Append(double value)
    {
        _row.Append(',');
        if (!double.IsNaN(value))
            _row.Append(value.ToString("0.###", CultureInfo.InvariantCulture));
    }
}
