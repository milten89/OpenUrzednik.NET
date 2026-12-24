using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using OpenUrzednik.Benchmarks.Alternatives.HashChain;
using OpenUrzednik.Benchmarks.Alternatives.MaskCandidates;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Alternatives.Checks;

/// <summary>
/// <c>scenario checks [--seconds S] [--workers N] [--mode latency|full|both] [--cap none,64,128,256]</c> (#464): whole checks, each
/// the chains of an account's mask candidates at the busiest bank (24 on the real day; made-up masks on the synthetic one) and their
/// lookups (<c>FindFirst</c> of the 24 hashes; the made-up accounts miss, so all 24 are looked up), per profile
/// (<see cref="CheckProfile"/>), each profile and mode in a child process of its own after an idle child. Latency: one worker, each
/// check timed. Full-core: N workers (default: the logical processors) each running checks in a loop, each with its own store (the
/// prototype stores aren't thread-safe), for checks per second with every core busy. Each check uses a new account, so no two checks
/// hash the same messages. With <c>--cap</c> each child runs under each memory cap (<see cref="MemoryCap"/>), one table per cap.
/// </summary>
internal static class ChecksScenario
{
    internal const string ChildCommand = "__check-child";

    private static readonly string[] Modes = ["latency", "full"];

    internal static int Run(CommandOptions options)
    {
        var seconds = options.GetDouble("--seconds", 10);
        var warmUp = options.GetDouble("--warmup", 1);
        var workers = options.GetInt("--workers", Environment.ProcessorCount);
        var mode = options.Get("--mode", "both");
        var modes = mode == "both" ? Modes : Modes.Contains(mode) ? new[] { mode } : throw new UsageException("--mode takes latency, full or both.");
        var caps = MemoryCap.Parse(options.Get("--cap"));
        if (workers < 1)
            throw new UsageException("--workers needs 1 or more.");

        var masks = MaskCandidateAlternatives.Masks();
        var (bank, count) = ChainInputs.BusiestBank(masks);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "Checks of made-up accounts at bank {0} ({1} masks: {2} chains and lookups per check), {3:0.#} s each after {4:0.#} s of warm-up; full-core: {5} workers.",
            bank, count, count + 1, seconds, warmUp, workers));
        Console.WriteLine();

        var failed = 0;
        var uncapped = new Dictionary<string, double>(StringComparer.Ordinal);
        var timeout = TimeSpan.FromSeconds((4 * (seconds + warmUp)) + 300);
        foreach (var cap in caps)
        {
            Console.WriteLine("### Checks per profile, memory cap: " + MemoryCap.Describe(cap));
            Console.WriteLine();
            string? mechanism = null;
            var rows = new List<string>();
            var children = new List<(string Profile, string Mode)> { ("idle", "-") };
            foreach (var profile in CheckProfiles.All)
                children.AddRange(modes.Select(m => (profile.ToString(), m)));

            foreach (var (profile, childMode) in children)
            {
                var arguments = new List<string>
                {
                    ChildCommand, profile, childMode,
                    "--seconds", seconds.ToString("R", CultureInfo.InvariantCulture),
                    "--warmup", warmUp.ToString("R", CultureInfo.InvariantCulture),
                    "--workers", (childMode == "full" ? workers : 1).ToString(CultureInfo.InvariantCulture),
                };
                ChildOutcome outcome;
                using (var child = MemoryCap.Start(arguments, cap))
                {
                    mechanism ??= child.Mechanism;
                    outcome = child.Finish(timeout);
                }

                rows.Add(Row(profile, childMode, cap, outcome, uncapped, ref failed));
            }

            PrintTable(mechanism, rows);
        }

        PrintLegend();
        return failed;
    }

    private static void PrintTable(string? mechanism, List<string> rows)
    {
        Console.WriteLine("Cap: " + mechanism);
        Console.WriteLine();
        Console.WriteLine("| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |");
        Console.WriteLine("|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|");
        foreach (var row in rows)
            Console.WriteLine(row);
        Console.WriteLine();
    }

    private static void PrintLegend()
    {
        Console.WriteLine("A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's");
        Console.WriteLine("store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;");
        Console.WriteLine("Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).");
        Console.WriteLine("Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.");
        Console.WriteLine("The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.");
        Console.WriteLine();
    }

    private static string Row(string profile, string mode, long? cap, ChildOutcome outcome, Dictionary<string, double> uncapped, ref int failed)
    {
        if (!outcome.Succeeded || outcome.Stats is null)
        {
            failed = 1;
            foreach (var line in outcome.Lines.Where(static line => !line.StartsWith("STATS ", StringComparison.Ordinal)).Take(5))
                Console.Error.WriteLine("  child: " + line);
            var peak = outcome.JobPeakCommit >= 0 ? ProcessMemory.Megabytes(outcome.JobPeakCommit) : "";
            return "| " + profile + " | " + mode + " | | | | | | | | | | | " + peak + " | | | | | " + outcome.Result + " |";
        }

        var values = SelfProcess.Values(outcome.Stats);
        var memory = ProcessMemory.Parse(values);
        var checksPerSecond = SelfProcess.Number(values, "checksPerSecond");
        var key = profile + "/" + mode;
        var result = "ok";
        if (cap is null)
            uncapped[key] = checksPerSecond;
        else if (uncapped.TryGetValue(key, out var baseline) && baseline > 0 && !double.IsNaN(checksPerSecond))
            result = string.Format(CultureInfo.InvariantCulture, "ok, {0:0.00}× uncapped checks/s", checksPerSecond / baseline);

        var idle = profile == "idle";
        return string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9} | {10} | {11} | {12} | {13} | {14} | {15} | {16} | {17} |",
            profile, mode, idle ? "-" : values["chains"], idle ? "-" : values["store"], idle ? "-" : values["workers"], idle ? "-" : values["checks"],
            idle ? "-" : checksPerSecond.ToString("N1", CultureInfo.InvariantCulture),
            Milliseconds(values, "mean", idle), Milliseconds(values, "p50", idle), Milliseconds(values, "p99", idle), Milliseconds(values, "max", idle),
            ProcessMemory.Megabytes(memory.PeakWorkingSet), ProcessMemory.Megabytes((long)SelfProcess.Number(values, "peakCommit")),
            ProcessMemory.Megabytes(memory.WorkingSet), ProcessMemory.Megabytes(memory.Private), ProcessMemory.Megabytes(memory.RssAnon),
            ProcessMemory.Megabytes(memory.RssFile), result);
    }

    private static string Milliseconds(IReadOnlyDictionary<string, string> values, string key, bool idle)
        => idle ? "-" : SelfProcess.Number(values, key).ToString("N2", CultureInfo.InvariantCulture);

    internal static int RunChild(CommandOptions options)
    {
        if (options.Positional.Count != 2)
            throw new UsageException("The check child needs a profile (or idle) and a mode (latency, full).");
        var seconds = options.GetDouble("--seconds", 10);
        var warmUp = options.GetDouble("--warmup", 1);
        var workers = options.GetInt("--workers", 1);
        options.ThrowIfUnknown();
        SelfProcess.WaitForGo();
        try
        {
            return Measure(options.Positional[0], seconds, warmUp, workers);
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

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "Each Worker owns the store it gets; the finally block disposes the workers built so far, also when opening a later one throws.")]
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each Worker owns the store it gets; the finally block disposes the workers built so far, also when opening a later one throws.")]
    private static int Measure(string profileName, double seconds, double warmUp, int workerCount)
    {
        var data = DataSet.OpenCurrent();
        string chainName = "-", storeName = "-";
        long checks = 0;
        var checksPerSecond = double.NaN;
        var times = Array.Empty<long>();
        if (profileName != "idle")
        {
            var profile = Compat.ParseEnum<CheckProfile>(profileName);
            var (name, chains) = CheckProfiles.Chains(profile);
            var store = CheckProfiles.Store(profile);
            chainName = name;
            storeName = store.ToString();
            var inputs = new CheckInputs(MaskCandidateAlternatives.Masks());
            inputs.Check();
            VerifyChains(inputs, chains, name);

            var workers = new List<Worker>(workerCount);
            try
            {
                for (var i = 0; i < workerCount; i++)
                    workers.Add(new Worker(inputs, chains, Profiles.Profiles.Open(store, data), i));

                (checks, checksPerSecond, times) = Run(workers.ToArray(), seconds, warmUp);
            }
            finally
            {
                // codeql[cs/missed-using-statement] The workers are built in a loop into a list, which a using can't hold: this block disposes each one built, also when a later one throws.
                foreach (var worker in workers)
                    worker.Dispose();
            }
        }

        Array.Sort(times);
        using var process = Process.GetCurrentProcess();
        var peakCommit = process.PeakPagedMemorySize64;
#if NET
        var allocated = GC.GetTotalAllocatedBytes();
#else
        var allocated = -1L;
#endif
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "STATS chains={0} store={1} workers={2} checks={3} checksPerSecond={4:F2} mean={5:F3} p50={6:F3} p99={7:F3} max={8:F3} peakCommit={9} allocated={10} {11}",
            chainName, storeName, workerCount, checks, checksPerSecond, Mean(times), Percentile(times, 0.50), Percentile(times, 0.99),
            times.Length == 0 ? double.NaN : ToMilliseconds(times[times.Length - 1]), peakCommit, allocated, ProcessMemory.Current().ToLine()));
        return 0;
    }

    // One check's digests against the baseline chain's, before anything is timed.
    private static void VerifyChains(CheckInputs inputs, Action<byte[], int, byte[]> chains, string name)
    {
        var messages = inputs.NewBuffer();
        inputs.Fill(424_242, messages);
        var expected = new byte[inputs.Count * 64];
        var actual = new byte[expected.Length];
        CandidateChains.Sequential(HashChains.Baseline, messages, inputs.Count, expected);
        chains(messages, inputs.Count, actual);
        Verifier.Expect(actual.AsSpan().SequenceEqual(expected), "the " + name + " chains give other digests than the baseline");
    }

    // Every worker on its own thread (not the pool: Speed's chains use it) runs checks until the end; the checks started in the warm-up
    // don't count. Returns the counted checks, checks per second over the measured window, and each counted check's time in ticks.
    private static (long Checks, double PerSecond, long[] Times) Run(Worker[] workers, double seconds, double warmUp)
    {
        var start = Stopwatch.GetTimestamp();
        var measureFrom = start + (long)(warmUp * Stopwatch.Frequency);
        var end = measureFrom + (long)(seconds * Stopwatch.Frequency);
        var threads = workers.Select(worker => new Thread(() => worker.Loop(measureFrom, end)) { IsBackground = true }).ToArray();
        foreach (var thread in threads)
            thread.Start();
        foreach (var thread in threads)
            thread.Join();

        var lastFinish = workers.Max(static worker => worker.LastFinish);
        var times = workers.SelectMany(static worker => worker.Times).ToArray();
        var window = (double)(lastFinish - measureFrom) / Stopwatch.Frequency;
        return (times.Length, window > 0 ? times.Length / window : double.NaN, times);
    }

    private static double Mean(long[] sorted) => sorted.Length == 0 ? double.NaN : ToMilliseconds(sorted.Average());

    private static double Percentile(long[] sorted, double p)
        => sorted.Length == 0 ? double.NaN : ToMilliseconds(sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)]);

    private static double ToMilliseconds(double ticks) => ticks * 1000 / Stopwatch.Frequency;

    /// <summary>One worker: its own messages, digests, hashes and store.</summary>
    private sealed class Worker(CheckInputs inputs, Action<byte[], int, byte[]> chains, IHashStore store, int index) : IDisposable
    {
        private readonly byte[] _messages = inputs.NewBuffer();
        private readonly byte[] _digests = new byte[inputs.Count * 64];
        private readonly WhiteListFlatFileHash[] _hashes = new WhiteListFlatFileHash[inputs.Count];

        // Accounts never repeat across workers: worker i takes the sequences from i * 10^12 on.
        private long _sequence = index * 1_000_000_000_000L;

        internal List<long> Times { get; } = new(4096);

        internal long LastFinish { get; private set; }

        internal int Found { get; private set; }

        internal void Loop(long measureFrom, long end)
        {
            while (true)
            {
                var started = Stopwatch.GetTimestamp();
                if (started >= end)
                    return;
                Check();
                var finished = Stopwatch.GetTimestamp();
                if (started >= measureFrom)
                {
                    Times.Add(finished - started);
                    LastFinish = finished;
                }
            }
        }

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The worker owns the store passed to its constructor.")]
        public void Dispose() => store.Dispose();

        private void Check()
        {
            inputs.Fill(_sequence++, _messages);
            chains(_messages, inputs.Count, _digests);
            for (var i = 0; i < _hashes.Length; i++)
                _hashes[i] = WhiteListFlatFileHash.FromBytes(_digests.AsSpan(i * 64, 64));
            if (store.FindFirst(_hashes, out _) >= 0)
                Found++;
        }
    }
}
