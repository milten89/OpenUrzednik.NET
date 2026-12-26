using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Scenarios;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Alternatives.Integrity;

/// <summary>
/// The <c>integrity</c> scenario (#505): what BenchmarkDotNet can't show, a day's first lookup in a fresh process (the CLI or serverless
/// case: the JIT, the mapping and the check included) and the working set it leaves, per variant
/// (<see cref="IntegrityVariant.ScenarioVariants"/>), each in a child process. A child opens the day, looks one active hit up (timed),
/// then makes <c>--lookups</c> lookups in all (hits and misses); the working set is taken before the opening, after the first lookup
/// and after the last. The second table damages one byte of a copy (of the hash the lookup looks for, of its index slot, and in a
/// block no lookup touches) and shows what each variant answers and when.
/// </summary>
/// <remarks>
/// <c>--cold</c>: on Linux the page cache is dropped before each child (<see cref="ScenarioCommand.DropCaches"/>); on Windows (.NET)
/// each child gets a fresh copy written with <c>FILE_FLAG_NO_BUFFERING</c> (<see cref="IntegrityImages.CopyUncached"/>), so none of its
/// pages is cached. Without it every file is read whole first, so each child starts warm.
/// </remarks>
internal static class IntegrityScenario
{
    internal const string ChildCommand = "__integrity-child";

    private static readonly string[] Damages = ["bucket", "slot", "untouched"];

    internal static int Run(DataSet data, CommandOptions options)
    {
        var lookups = options.GetInt("--lookups", 1000);
        var runs = options.GetInt("--runs", 3);
        var cold = options.Has("--cold");
        var only = options.Get("--variants");
        var variants = IntegrityVariant.ScenarioVariants
            .Where(variant => only is null || only.Split(',').Contains(variant.Name, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (variants.Count == 0)
            throw new UsageException("--variants names none of: " + string.Join(", ", IntegrityVariant.ScenarioVariants.Select(variant => variant.Name)));
        if (cold && !CanRunCold())
            throw new UsageException("--cold needs Linux (passwordless sudo for drop_caches) or Windows with .NET (uncached copies).");

        foreach (var variant in variants)
            IntegrityImages.Ensure(data, variant);
        var work = data.PrepareWorkDirectory("integrity");
        var targets = DamageTargets.Find(data);
        Console.WriteLine("Cache: " + (cold ? RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "cold (a fresh uncached copy per child)" : "cold (page cache dropped before each child)" : "warm (every file read whole before each child)"));
        Console.WriteLine();

        var failed = PrintFirstLookups(data, variants, lookups, runs, cold, work);
        failed |= PrintDetection(data, variants, cold, work, targets);
        PathUtil.EmptyDirectory(work);
        return failed;
    }

    internal static int RunChild(CommandOptions options)
    {
        if (options.Positional.Count != 1)
            throw new UsageException("The integrity child needs a variant.");
        var variant = IntegrityVariant.Parse(options.Positional[0]);
        var lookups = options.GetInt("--lookups", 1000);
        var dayPath = options.Get("--day") ?? throw new UsageException("The integrity child needs --day.");
        var sidecarPath = options.Get("--sidecar");
        var damaged = options.Has("--damaged");
        options.ThrowIfUnknown();
        SelfProcess.WaitForGo();

        var data = DataSet.OpenCurrent();
        var queries = QuerySet.Load(data.QueriesPath);
        var before = ProcessMemory.Current();
        var stopwatch = Stopwatch.StartNew();
        var outcome = OpenAndLookUp(variant, dayPath, sidecarPath, data, queries.ActiveHits[0], out var store);
        var firstMs = stopwatch.Elapsed.TotalMilliseconds;
        var afterFirst = ProcessMemory.Current();
        var restMs = double.NaN;
        var blocks = -1L;
        ProcessMemory afterAll;
        using (store)
        {
            if (store is not null && !damaged)
            {
                stopwatch.Restart();
                if (!LookUpRest(store, queries, lookups))
                    outcome = "WRONG";
                restMs = stopwatch.Elapsed.TotalMilliseconds;
            }

            blocks = (store as IntegrityStore)?.BlocksChecked ?? -1;

            // Still mapped: the pages the lookups touched count.
            afterAll = ProcessMemory.Current();
        }

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "STATS firstMs={0:F3} restMs={1:F3} outcome={2} blocks={3} ws0={4} ws1={5} ws2={6} private2={7} rssFile1={8} rssFile2={9}",
            firstMs, restMs, outcome, blocks, before.WorkingSet, afterFirst.WorkingSet, afterAll.WorkingSet, afterAll.Private, afterFirst.RssFile, afterAll.RssFile));
        return 0;
    }

    // Opens the variant and looks the target up: right, WRONG, or where the damage was detected (the store is null then).
    private static string OpenAndLookUp(IntegrityVariant variant, string dayPath, string? sidecarPath, DataSet data, WhiteListFlatFileHash target,
        out IHashStore? store)
    {
        store = null;
        var stage = "open";
        try
        {
            store = variant.Mode == IntegrityMode.Library
                ? LibraryHotStore.Open(Path.GetDirectoryName(dayPath)!, data.Day)
                : IntegrityStore.Open(variant, dayPath, sidecarPath, data);
            stage = "lookup";
            return store.Find(target) == WhiteListFlatFileList.Active ? "right" : "WRONG";
        }
        catch (InvalidDataException)
        {
            store?.Dispose();
            store = null;
            return "detected-" + stage;
        }
    }

    // The lookups after the first: active hits and misses in turn; whether every answer was right.
    private static bool LookUpRest(IHashStore store, QuerySet queries, int lookups)
    {
        var found = 0;
        for (var i = 1; i < lookups; i++)
        {
            var hashes = (i & 1) == 0 ? queries.ActiveHits : queries.Misses;
            if (store.Find(hashes[i % hashes.Length]) != WhiteListFlatFileList.None)
                found++;
        }

        return found == (lookups - 1) / 2;
    }

    private static bool CanRunCold()
    {
        if (File.Exists("/proc/sys/vm/drop_caches"))
            return true;
#if NET
        return OperatingSystem.IsWindows();
#else
        return false;
#endif
    }

    private static int PrintFirstLookups(DataSet data, List<IntegrityVariant> variants, int lookups, int runs, bool cold, string work)
    {
        Console.WriteLine("### Integrity: a day's first lookup in a fresh process, median of " + runs.ToString(CultureInfo.InvariantCulture) + " runs");
        Console.WriteLine();
        Console.WriteLine("| Variant | First lookup ms | Min ms | Process ms | Then µs/lookup | Blocks checked | WS before MB | WS after 1st MB | WS after " + lookups.ToString(CultureInfo.InvariantCulture) + " MB | Private MB | RssFile after 1st MB | RssFile after all MB | Outcome |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|");
        var failed = 0;
        foreach (var variant in variants)
        {
            var results = new List<(Dictionary<string, string> Values, double ProcessMs)>();
            for (var run = 0; run < runs; run++)
            {
                var (values, processMs) = RunChild(data, variant, lookups, cold, work, damage: null, targets: null);
                if (values is null)
                {
                    failed = 1;
                    break;
                }

                results.Add((values, processMs));
            }

            if (results.Count != runs)
            {
                Console.WriteLine("| " + variant.Name + " | FAILED | | | | | | | | | | | |");
                continue;
            }

            var first = Median(results.Select(result => SelfProcess.Number(result.Values, "firstMs")));
            var min = results.Min(result => SelfProcess.Number(result.Values, "firstMs"));
            var process = Median(results.Select(result => result.ProcessMs));
            var rest = Median(results.Select(result => SelfProcess.Number(result.Values, "restMs"))) * 1000 / Math.Max(1, lookups - 1);
            var last = results[results.Count - 1].Values;
            var outcomes = string.Join(",", results.Select(result => result.Values["outcome"]).Distinct());
            if (!string.Equals(outcomes, "right", StringComparison.Ordinal))
                failed = 1;
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1:N2} | {2:N2} | {3:N0} | {4:N2} | {5} | {6} | {7} | {8} | {9} | {10} | {11} | {12} |",
                variant.Name, first, min, process, rest, last["blocks"], Mb(last, "ws0"), Mb(last, "ws1"), Mb(last, "ws2"), Mb(last, "private2"),
                Mb(last, "rssFile1"), Mb(last, "rssFile2"), outcomes));
        }

        Console.WriteLine();
        Console.WriteLine("First lookup: the opening (mapping, header, the variant's check) and one active hit, timed in the child; Process: the");
        Console.WriteLine("child's start to its exit, timed by the parent (the runtime's start, loading the 65,536 known answers, the JIT included).");
        Console.WriteLine("WS: the working set (mapped pages count while resident); RssFile: Linux's file-backed resident pages (n/a elsewhere).");
        Console.WriteLine();
        return failed;
    }

    private static int PrintDetection(DataSet data, List<IntegrityVariant> variants, bool cold, string work, DamageTargets targets)
    {
        Console.WriteLine("### Integrity: one damaged byte (XOR 0x10) in a copy, one lookup of an active hit");
        Console.WriteLine();
        Console.WriteLine("| Variant | " + string.Join(" | ", Damages.Select(damage => damage + ": outcome | ms")) + " |");
        Console.WriteLine("|---|" + string.Concat(Enumerable.Repeat("---|--:|", Damages.Length)));
        var failed = 0;
        foreach (var variant in variants)
        {
            var cells = new List<string>();
            foreach (var damage in Damages)
            {
                var (values, _) = RunChild(data, variant, 1, cold, work, damage, targets);
                if (values is null)
                {
                    failed = 1;
                    cells.Add("FAILED | ");
                    continue;
                }

                cells.Add(values["outcome"] + " | " + SelfProcess.Number(values, "firstMs").ToString("N2", CultureInfo.InvariantCulture));
            }

            Console.WriteLine("| " + variant.Name + " | " + string.Join(" | ", cells) + " |");
        }

        Console.WriteLine();
        Console.WriteLine("bucket: a byte of the hash the lookup looks for; slot: a byte of the lookup's index slot; untouched: a byte of the");
        Console.WriteLine("active list in a block no lookup of the run touches. right: the right answer (the damage wasn't read, or not detected);");
        Console.WriteLine("WRONG: a wrong answer, silently; detected-open / detected-lookup: refused at the opening or by the lookup. ms: the child's");
        Console.WriteLine("opening and lookup until that outcome.");
        Console.WriteLine();
        return failed;
    }

    // One child: its files prepared (copied uncached or damaged as asked, else read whole so they're cached), then started and timed.
    private static (Dictionary<string, string>? Values, double ProcessMs) RunChild(DataSet data, IntegrityVariant variant, int lookups, bool cold, string work,
        string? damage, DamageTargets? targets)
    {
        var windowsCold = cold && RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var (dayPath, sidecarPath, copies) = PrepareFiles(data, variant, windowsCold, work, damage is null ? -1 : targets!.Offset(damage));
        if (windowsCold)
        {
            // The copies are uncached already.
        }
        else if (cold)
        {
            ScenarioCommand.DropCaches();
        }
        else
        {
            ReadWhole(dayPath);
            if (sidecarPath is not null)
                ReadWhole(sidecarPath);
        }

        var arguments = new List<string> { ChildCommand, variant.Name, "--lookups", lookups.ToString(CultureInfo.InvariantCulture), "--day", dayPath };
        if (sidecarPath is not null)
            arguments.AddRange(["--sidecar", sidecarPath]);
        if (damage is not null)
            arguments.Add("--damaged");
        var stopwatch = Stopwatch.StartNew();
        ChildOutcome outcome;
        using (var child = MemoryCap.Start(arguments, null))
            outcome = child.Finish(TimeSpan.FromMinutes(10));
        var processMs = stopwatch.Elapsed.TotalMilliseconds;
        foreach (var copy in copies)
            PathUtil.DeleteQuietly(copy);
        if (outcome.Stats is not { } stats || !outcome.Succeeded)
        {
            Console.Error.WriteLine(variant.Name + (damage is null ? "" : " (" + damage + ")") + ": the child failed, exit code " + outcome.ExitCode.ToString(CultureInfo.InvariantCulture));
            return (null, processMs);
        }

        return (SelfProcess.Values(stats), processMs);
    }

    // The files a child maps: the variant's own, or copies in the work folder (uncached, or with the byte at damageOffset damaged).
    private static (string DayPath, string? SidecarPath, List<string> Copies) PrepareFiles(DataSet data, IntegrityVariant variant, bool uncached, string work,
        long damageOffset)
    {
        var dayPath = variant.DayPath(data);
        var sidecarPath = variant.SidecarPath(data);
        var copies = new List<string>();
        if (!uncached && damageOffset < 0)
            return (dayPath, sidecarPath, copies);

        // The library's store needs its file named for the day, alone in its directory.
        var directory = Path.Join(work, "child");
        Directory.CreateDirectory(directory);
        var copy = variant.Mode == IntegrityMode.Library ? IntegrityImages.HotDayPath(directory, data.Day) : Path.Join(directory, "day.bin");
        Copy(dayPath, copy, uncached);
        if (damageOffset >= 0)
            Flip(copy, damageOffset);
        copies.Add(copy);
        if (sidecarPath is not null)
        {
            var sidecarCopy = Path.Join(directory, "day.bin.blocks");
            Copy(sidecarPath, sidecarCopy, uncached);
            copies.Add(sidecarCopy);
            sidecarPath = sidecarCopy;
        }

        return (copy, sidecarPath, copies);
    }

    private static void Copy(string source, string destination, bool uncached)
    {
        if (uncached)
            IntegrityImages.CopyUncached(source, destination);
        else
            File.Copy(source, destination, overwrite: true);
    }

    private static void Flip(string path, long offset)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1);
        file.Position = offset;
        var value = file.ReadByte();
        file.Position = offset;
        file.WriteByte((byte)(value ^ 0x10));
    }

    private static void ReadWhole(string path)
    {
        var buffer = new byte[1 << 20];
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        while (file.Read(buffer, 0, buffer.Length) != 0)
        {
            // Read only to bring the file into the page cache.
        }
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(value => value).ToArray();
        return sorted.Length == 0 ? double.NaN : sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private static string Mb(Dictionary<string, string> values, string key) => ProcessMemory.Megabytes((long)SelfProcess.Number(values, key));
}

/// <summary>
/// Where the detection runs damage a day file, from the first active hit of the known answers (the one a damaged child looks up): that
/// hash in its bucket, its slot of the active index, and a byte of the active list at least 1 MiB from that bucket (no block of 64 KiB
/// or less holds both). The offsets are the same in the format-1 file and in a format-2 file, which only adds after the data.
/// </summary>
internal sealed class DamageTargets
{
    private DamageTargets(long bucket, long slot, long untouched)
    {
        Bucket = bucket;
        Slot = slot;
        Untouched = untouched;
    }

    internal long Bucket { get; }

    internal long Slot { get; }

    internal long Untouched { get; }

    internal static DamageTargets Find(DataSet data)
    {
        var day = DayFile.Open(data.BinaryPath);
        var queries = QuerySet.Load(data.QueriesPath);
        Span<byte> hash = stackalloc byte[WhiteListFlatFileHash.Size];
        queries.ActiveHits[0].CopyTo(hash);
        var prefix = HashStores.Prefix(hash);
        var slot = day.IndexOffset(WhiteListFlatFileList.Active) + ((long)prefix * sizeof(uint));
        var slots = new byte[2 * sizeof(uint)];
        using (var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            file.Position = slot;
            DayFile.ReadExactly(file, slots, slots.Length);
        }

        long start = BinaryPrimitives.ReadUInt32LittleEndian(slots);
        long end = BinaryPrimitives.ReadUInt32LittleEndian(slots.AsSpan(sizeof(uint)));
        var bucketBytes = new byte[(end - start) * WhiteListFlatFileHash.Size];
        using (var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            file.Position = BinaryDayFormat.ActiveListOffset + (start * WhiteListFlatFileHash.Size);
            DayFile.ReadExactly(file, bucketBytes, bucketBytes.Length);
        }

        // The looked-up hash itself: undetected, its damage makes the lookup miss it (a wrong answer), whatever the search's path.
        var position = -1L;
        for (var i = 0L; i < end - start && position < 0; i++)
        {
            if (bucketBytes.AsSpan((int)(i * WhiteListFlatFileHash.Size), WhiteListFlatFileHash.Size).SequenceEqual(hash))
                position = start + i;
        }

        if (position < 0)
            throw new InvalidOperationException("The first active hit isn't in its bucket: run prepare again.");
        var bucket = BinaryDayFormat.ActiveListOffset + (position * WhiteListFlatFileHash.Size) + 20;
        var listBytes = day.ActiveCount * WhiteListFlatFileHash.Size;
        var untouched = BinaryDayFormat.ActiveListOffset + (listBytes / 2);
        if (Math.Abs(untouched - bucket) < (1 << 20))
            untouched = BinaryDayFormat.ActiveListOffset + (listBytes / 4);
        return new DamageTargets(bucket, slot, untouched + 20);
    }

    internal long Offset(string damage) => damage switch
    {
        "bucket" => Bucket,
        "slot" => Slot,
        _ => Untouched,
    };
}
