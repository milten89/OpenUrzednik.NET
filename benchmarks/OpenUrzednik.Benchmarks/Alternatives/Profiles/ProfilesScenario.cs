using System.Diagnostics;
using System.Globalization;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Scenarios;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Alternatives.Profiles;

/// <summary>
/// The <c>profiles</c> scenario (#464, step 10): what BenchmarkDotNet can't show, each profile's peak memory. Each store and each
/// refresh runs alone in a child process (the peak is per process), started from this one: an idle child first (the runtime's own
/// share), then each store (open, then every known hash looked up <c>--lookups</c> times), then each refresh (7z → day file once,
/// checked against <c>day.bin</c>). With <c>--drop-caches</c> (Linux) the page cache is dropped before each child, so the stores open
/// cold. With <c>--cap</c> each child runs under each memory cap (<see cref="MemoryCap"/>), one table per cap.
/// </summary>
internal static class ProfilesScenario
{
    internal const string ChildCommand = "__profile-child";

    internal static int Run(DataSet data, CommandOptions options)
    {
        var rounds = options.GetInt("--lookups", 4);
        var dropCaches = options.Has("--drop-caches");
        var caps = MemoryCap.Parse(options.Get("--cap"));
        var failed = 0;
        var children = new List<(string Kind, string Variant)> { ("idle", "-") };
        children.AddRange(Profiles.Stores.Select(store => ("store", store.ToString())));
        if (data.HasArchive)
            children.AddRange(Profiles.Refreshes.Select(refresh => ("refresh", refresh.ToString())));
        foreach (var cap in caps)
        {
            Console.WriteLine("### Profiles: peak memory per store and per refresh, each in its own process" + (caps.Count > 1 || cap is not null ? ", memory cap: " + MemoryCap.Describe(cap) : ""));
            Console.WriteLine();
            var rows = new List<string>();
            string? mechanism = null;
            foreach (var (kind, variant) in children)
            {
                if (dropCaches)
                    ScenarioCommand.DropCaches();
                var (row, succeeded) = RunOneChild(kind, variant, rounds, cap, ref mechanism);
                if (!succeeded)
                    failed = 1;
                rows.Add(row);
            }

            PrintTable(cap, mechanism, rows);
        }

        PrintLegend();
        return failed;
    }

    // One child process (a store, a refresh or the idle runtime) and its table row.
    private static (string Row, bool Succeeded) RunOneChild(string kind, string variant, int rounds, long? cap, ref string? mechanism)
    {
        ChildOutcome outcome;
        using (var child = MemoryCap.Start([ChildCommand, kind, variant, "--lookups", rounds.ToString(CultureInfo.InvariantCulture)], cap))
        {
            mechanism ??= child.Mechanism;
            outcome = child.Finish(TimeSpan.FromMinutes(30));
        }

        if (outcome.Stats is not { } stats || !outcome.Succeeded)
        {
            var peak = outcome.JobPeakCommit >= 0 ? ProcessMemory.Megabytes(outcome.JobPeakCommit) : "";
            return ("| " + kind + " | " + variant + " | " + (cap is null ? "FAILED (exit code " + outcome.ExitCode.ToString(CultureInfo.InvariantCulture) + ")" : outcome.Result)
                + " | | | " + peak + " | | | | | |", false);
        }

        var values = SelfProcess.Values(stats);
        var memory = ProcessMemory.Parse(values);
        return (string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:N1} | {3} | {4} | {5} | {6} | {7} | {8} | {9} | {10} |",
            kind, variant, SelfProcess.Number(values, "ms"),
            double.IsNaN(SelfProcess.Number(values, "lookupsPerSecond")) ? "-" : SelfProcess.Number(values, "lookupsPerSecond").ToString("N0", CultureInfo.InvariantCulture),
            ProcessMemory.Megabytes(memory.PeakWorkingSet), ProcessMemory.Megabytes((long)SelfProcess.Number(values, "peakCommit")),
            ProcessMemory.Megabytes(memory.WorkingSet), ProcessMemory.Megabytes(memory.Private), ProcessMemory.Megabytes(memory.RssAnon),
            ProcessMemory.Megabytes(memory.RssFile), ProcessMemory.Megabytes((long)SelfProcess.Number(values, "allocated"))), true);
    }

    private static void PrintTable(long? cap, string? mechanism, List<string> rows)
    {
        if (cap is not null)
        {
            Console.WriteLine("Cap: " + mechanism);
            Console.WriteLine();
        }

        Console.WriteLine("| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |");
        Console.WriteLine("|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|");
        foreach (var row in rows)
            Console.WriteLine(row);
        Console.WriteLine();
    }

    private static void PrintLegend()
    {
        Console.WriteLine("Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the");
        Console.WriteLine("private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its");
        Console.WriteLine("working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row");
        Console.WriteLine("for what a variant adds to the runtime. Under a cap, a killed child's peak commit is the Job Object's PeakProcessMemoryUsed.");
        Console.WriteLine();
    }

    internal static async Task<int> RunChildAsync(CommandOptions options)
    {
        if (options.Positional.Count != 2)
            throw new UsageException("The profile child needs a kind (idle, store, refresh) and a variant.");
        var rounds = options.GetInt("--lookups", 4);
        options.ThrowIfUnknown();
        SelfProcess.WaitForGo();
        try
        {
            return await RunChildAsync(options, rounds).ConfigureAwait(false);
        }
        catch (OutOfMemoryException)
        {
            return ChildExitCodes.OutOfMemory;
        }
        catch (AggregateException exception) when (ChildExitCodes.IsOutOfMemory(exception))
        {
            return ChildExitCodes.OutOfMemory;
        }
    }

    // Opens the store (timed), then looks every known hash up <paramref name="rounds"/> times (timed) and checks the hits.
    private static (double Milliseconds, double LookupsPerSecond) RunStoreChild(DataSet data, string variant, int rounds)
    {
        var queries = QuerySet.Load(data.QueriesPath);
        var all = queries.ActiveHits.Concat(queries.ExemptHits).Concat(queries.Misses).ToArray();
        var stopwatch = Stopwatch.StartNew();
        using var store = Profiles.Open(Compat.ParseEnum<ProfileStore>(variant), data);
        var milliseconds = stopwatch.Elapsed.TotalMilliseconds;
        var found = 0;
        stopwatch.Restart();
        for (var round = 0; round < rounds; round++)
        {
            foreach (var hash in all)
            {
                if (store.Find(hash) != WhiteListFlatFileList.None)
                    found++;
            }
        }

        var lookupsPerSecond = (double)rounds * all.Length / stopwatch.Elapsed.TotalSeconds;
        Verifier.Expect(found == rounds * (queries.ActiveHits.Length + queries.ExemptHits.Length), "the store found another number of hits");
        return (milliseconds, lookupsPerSecond);
    }

    private static async Task<int> RunChildAsync(CommandOptions options, int rounds)
    {
        var data = DataSet.OpenCurrent();
        var kind = options.Positional[0];
        var variant = options.Positional[1];
        var stopwatch = Stopwatch.StartNew();
        double milliseconds = 0;
        var lookupsPerSecond = double.NaN;
        switch (kind)
        {
            case "idle":
                break;
            case "store":
                (milliseconds, lookupsPerSecond) = RunStoreChild(data, variant, rounds);
                break;

            case "refresh":
                {
                    var work = data.PrepareWorkDirectory("profiles");
                    var output = PathUtil.Join(work, "refresh-" + variant + ".bin");
                    PathUtil.DeleteQuietly(output);
                    stopwatch.Restart();
                    var result = await Profiles.RefreshAsync(Compat.ParseEnum<RefreshProfile>(variant), data, output, work).ConfigureAwait(false);
                    milliseconds = stopwatch.Elapsed.TotalMilliseconds;
                    Verifier.CheckDay(result, data, "the " + variant + " refresh");
                    Verifier.CheckSameFile(data.BinaryPath, output, "the " + variant + " refresh's day file");
                    PathUtil.DeleteQuietly(output);
                    break;
                }

            default:
                throw new UsageException("Unknown profile child kind '" + kind + "'.");
        }

        using var process = Process.GetCurrentProcess();
        var peakCommit = process.PeakPagedMemorySize64;
#if NET
        var allocated = GC.GetTotalAllocatedBytes();
#else
        var allocated = -1L;
#endif
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "STATS ms={0:F1} lookupsPerSecond={1} peakCommit={2} allocated={3} {4}",
            milliseconds, lookupsPerSecond.ToString("F0", CultureInfo.InvariantCulture), peakCommit, allocated, ProcessMemory.Current().ToLine()));
        return 0;
    }
}
