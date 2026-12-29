using System.Diagnostics;
using System.Globalization;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Scenarios;

/// <summary>
/// <c>scenario end-to-end [--source archive|binary|all] [--runs N] [--profile memory|balanced|speed] [--decode single|inline]</c>: a kept
/// file to a checked day file through the package's public API (<c>OpenArchiveAsync</c> for the <c>.7z</c>, <c>OpenBinaryAsync</c> for
/// the binary day file), each run in a fresh process: wall clock, peak working set, managed heap, and the peak disk use of the work
/// folder (sampled every 10 ms, and as the drop of the volume's free space, which also sees files the sampler can't size).
/// <c>--profile</c> (#485) sets the options' profile (Balanced by default). <c>--decode</c> (#487) sets the archive's decode method,
/// whatever the profile: <c>single</c> (the single stream) or <c>inline</c> (the pipelined decode, with the SHA-512 inline; the run of
/// 28.12.2026 also had <c>thread</c>, the SHA-512 on its own thread, since removed); without it the profile decides.
/// </summary>
internal static class EndToEndScenario
{
    internal static async Task<int> RunAsync(DataSet data, CommandOptions options)
    {
        var source = options.Get("--source", "all");
        var runs = options.GetInt("--runs", 3);
        var profile = ProfileOf(options);
        var decode = DecodeOf(options);
        var sources = source == "all" ? new[] { "archive", "binary" } : [source];
        foreach (var name in sources)
        {
            if (name != "archive" && name != "binary")
                throw new UsageException("--source is archive, binary or all.");
        }

        Console.WriteLine("### End to end: a kept file to a checked day file (each run in a fresh process)");
        Console.WriteLine();
        Console.WriteLine("| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        var failed = 0;
        foreach (var name in sources)
        {
            if (name == "archive" && !data.HasArchive)
            {
                Console.WriteLine("| .7z | - | skipped: the data set has no .7z (7-Zip wasn't found by prepare) | | | | | | |");
                continue;
            }

            for (var run = 1; run <= runs; run++)
            {
                if (!await RunOnceAsync(name, run, profile, decode).ConfigureAwait(false))
                    failed = 1;
            }
        }

        Console.WriteLine();
        Console.WriteLine("Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:");
        Console.WriteLine("GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.");
        Console.WriteLine();
        return failed;
    }

    // One fresh child process and its table row; false when the child failed.
    private static async Task<bool> RunOnceAsync(string name, int run, string profile, string? decode)
    {
        string[] arguments = decode is null
            ? ["scenario", ScenarioCommand.ChildCommand, "--source", name, "--profile", profile]
            : ["scenario", ScenarioCommand.ChildCommand, "--source", name, "--profile", profile, "--decode", decode];
        using var child = SelfProcess.Start(arguments);
        child.StandardInput.Close();
        string? result = null;
        string? line;
        while ((line = await child.StandardOutput.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            if (line.StartsWith("RESULT ", StringComparison.Ordinal))
                result = line;
            else
                await Console.Error.WriteLineAsync("  child: " + line).ConfigureAwait(false);
        }

        await child.WaitForExitAsync().ConfigureAwait(false);
        if (child.ExitCode != 0 || result is null)
        {
            Console.WriteLine(FormattableString.Invariant($"| {Label(name, profile, decode)} | {run} | FAILED (exit code {child.ExitCode}) | | | | | | |"));
            return false;
        }

        var values = SelfProcess.Values(result);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:N0} | {3} | {4} | {5} | {6} | {7} | {8} |",
            Label(name, profile, decode), run, SelfProcess.Number(values, "wallMs"), Mb(values, "peakWs"), Mb(values, "managedPeak"),
            Mb(values, "allocated"), Mb(values, "dirPeak"), Mb(values, "freeDrop"), Mb(values, "dayFile")));
        return true;
    }

    /// <summary>One measured run, in a process of its own; prints one <c>RESULT</c> line.</summary>
    internal static async Task<int> RunChildAsync(DataSet data, CommandOptions options)
    {
        var source = options.Get("--source", "archive");
        var work = data.PrepareWorkDirectory("end-to-end");
        var root = Path.GetPathRoot(Path.GetFullPath(work))!;
        using var http = new HttpClient();
        var client = new WhiteListFlatFileDownloadClient(http, new WhiteListFlatFileOptions
        {
            WorkDirectory = work,
            Profile = ProfileOf(options) switch { "memory" => WhiteListFlatFileProfile.Memory, "speed" => WhiteListFlatFileProfile.Speed, _ => WhiteListFlatFileProfile.Balanced },
            DecodeMethod = DecodeOf(options) switch
            {
                "single" => WhiteListFlatFileDecodeMethod.SingleStream,
                "inline" => WhiteListFlatFileDecodeMethod.Pipelined,
                _ => null,
            },
        });

#pragma warning disable S1215 // The scenario measures the child's managed heap and allocations: a full collection first gives every run the same clean baseline.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
#pragma warning restore S1215
        using var sampler = new Sampler(work, root);
        var allocatedBefore = Allocated();
        var stopwatch = Stopwatch.StartNew();
        OpenUrzednik.Core.OpenUrzednikResult<WhiteListFlatFileDay> result;
        using (var file = new FileStream(source == "archive" ? data.ArchivePath : data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous))
        {
            result = source == "archive"
                ? await client.OpenArchiveAsync(data.Day.ToPublicDate(), file).ConfigureAwait(false)
                : await client.OpenBinaryAsync(data.Day.ToPublicDate(), file).ConfigureAwait(false);
        }

        stopwatch.Stop();
        sampler.Stop();
        var allocated = allocatedBefore < 0 ? -1 : Allocated() - allocatedBefore;
        Verifier.Expect(result.IsSuccess, "the restore failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        using var day = result.Value;
        Verifier.CheckDay(day, data, "the end-to-end restore");
        var dayFile = Directory.GetFiles(work, "*.bin").Sum(path => new FileInfo(path).Length);
        var memory = ProcessMemory.Current();
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "RESULT wallMs={0:F0} peakWs={1} managedPeak={2} allocated={3} dirPeak={4} freeDrop={5} dayFile={6}",
            stopwatch.Elapsed.TotalMilliseconds, memory.PeakWorkingSet, sampler.ManagedPeak, allocated, sampler.DirectoryPeak, sampler.FreeSpaceDrop, dayFile));
        return 0;
    }

    private static string Label(string source, string profile, string? decode)
    {
        var label = source == "archive" ? ".7z (OpenArchiveAsync" : "binary (OpenBinaryAsync";
        if (profile != "balanced")
            label += ", " + profile;
        if (source == "archive" && decode is not null)
            label += decode == "single" ? ", single stream" : ", pipelined, SHA-512 " + decode;
        return label + ")";
    }

    private static string ProfileOf(CommandOptions options)
    {
        var profile = options.Get("--profile", "balanced");
        return profile is "memory" or "balanced" or "speed" ? profile : throw new UsageException("--profile is memory, balanced or speed.");
    }

    // null without --decode: the profile decides.
    private static string? DecodeOf(CommandOptions options)
    {
        if (!options.Has("--decode"))
            return null;
        var decode = options.Get("--decode", "single");
        return decode is "single" or "inline" ? decode : throw new UsageException("--decode is single or inline.");
    }

    private static string Mb(IReadOnlyDictionary<string, string> values, string key)
    {
        var value = SelfProcess.Number(values, key);
        return double.IsNaN(value) || value < 0 ? "n/a" : (value / 1e6).ToString("N1", CultureInfo.InvariantCulture);
    }

    private static long Allocated()
    {
#if NET
        return GC.GetTotalAllocatedBytes(precise: true);
#else
        return -1;
#endif
    }

    /// <summary>Samples the work folder's size, the volume's free space and the managed heap every 10 ms on a thread of its own.</summary>
    private sealed class Sampler : IDisposable
    {
        private readonly string _directory;
        private readonly DriveInfo _drive;
        private readonly long _freeBefore;
        private readonly Thread _thread;
        private volatile bool _stop;
        private long _minFree;

        internal Sampler(string directory, string root)
        {
            _directory = directory;
            _drive = new DriveInfo(root);
            _freeBefore = _drive.AvailableFreeSpace;
            _minFree = _freeBefore;
            _thread = new Thread(Loop) { IsBackground = true, Name = "end-to-end sampler" };
            _thread.Start();
        }

        internal long DirectoryPeak { get; private set; }

        internal long ManagedPeak { get; private set; }

        internal long FreeSpaceDrop => _freeBefore - _minFree;

        internal void Stop()
        {
            _stop = true;
            _thread.Join();
            Sample();
        }

        public void Dispose()
        {
            if (!_stop)
                Stop();
        }

        private void Loop()
        {
            while (!_stop)
            {
                Sample();
                Thread.Sleep(10);
            }
        }

        private void Sample()
        {
            long size = 0;
            foreach (var file in new DirectoryInfo(_directory).GetFiles())
            {
                try
                {
                    file.Refresh();
                    size += file.Length;
                }
                catch (FileNotFoundException)
                {
                    // Deleted between the listing and the size.
                }
            }

            DirectoryPeak = Math.Max(DirectoryPeak, size);
            ManagedPeak = Math.Max(ManagedPeak, GC.GetTotalMemory(false));
            _minFree = Math.Min(_minFree, _drive.AvailableFreeSpace);
        }
    }
}
