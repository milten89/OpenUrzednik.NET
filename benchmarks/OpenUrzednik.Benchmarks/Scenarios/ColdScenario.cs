using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using OpenUrzednik.Benchmarks.Alternatives.Profiles;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Scenarios;

/// <summary>
/// <c>scenario cold [--store kind|all] [--lookups N] [--drop-caches]</c>: the cost of the first lookups after the page cache lost the
/// day, per store, each lookup timed on its own (first, median, 90th and 99th percentile, maximum), then the same lookups again warm.
/// With <c>--drop-caches</c> (Linux, sudo) the page cache is dropped before each store opens, and before the validator and the two
/// restores, which are timed cold and warm too. On Windows there is no such drop: the RandomAccess store also runs uncached
/// (<c>FILE_FLAG_NO_BUFFERING</c>), which approximates a cold cache (the disk's own cache still answers), and the other rows are warm.
/// With every store, two rows of #464 follow: the Balanced profile's mapped store without and with #461's hint.
/// </summary>
internal static class ColdScenario
{
    internal static async Task<int> RunAsync(DataSet data, CommandOptions options)
    {
        var lookups = options.GetInt("--lookups", 1000);
        var dropCaches = options.Has("--drop-caches");
        var storeOption = options.Get("--store", "all");
        var stores = HashStores.ParseList(storeOption);
        var queries = QuerySet.Load(data.QueriesPath);
        var all = Interleave(queries).Take(lookups).ToArray();
        var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        if (dropCaches)
            ScenarioCommand.DropCaches();

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "### Cold cache: {0} lookups each, timed one by one ({1})", all.Length,
            dropCaches ? "page cache dropped before each row" : windows ? "Windows: uncached reads approximate a cold cache, other rows warm" : "warm: add --drop-caches for a cold page cache"));
        Console.WriteLine();
        Console.WriteLine("| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |");
        Console.WriteLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var kind in stores)
            MeasureStore(kind, data, all, dropCaches, windows, queries);

        // #464: the Balanced profile's mapped store without and with #461's hint (random access for the mapping, the indexes and
        // masks touched at open), so the hint is measured cold next to the plain mapped store. Only with every store (--store all).
        if (string.Equals(storeOption, "all", StringComparison.OrdinalIgnoreCase))
            MeasureBalancedProfiles(data, all, dropCaches, queries);

        Console.WriteLine();
        Console.WriteLine("### Restore and validation, cold then warm");
        Console.WriteLine();
        Console.WriteLine("| Step | Cache | Wall ms |");
        Console.WriteLine("|---|---|---:|");
        if (dropCaches)
            await RestoreRowsAsync(data).ConfigureAwait(false);
        else
            Console.WriteLine("| (all) | - | not measured cold: needs --drop-caches (Linux); the warm times are BenchmarkDotNet's (BinaryValidatorBenchmarks, ColdFormatBenchmarks) |");

        Console.WriteLine();
        return 0;
    }

    private static void MeasureStore(StoreKind kind, DataSet data, WhiteListFlatFileHash[] all, bool dropCaches, bool windows, QuerySet queries)
    {
        // JIT and type loading of this store kind happen here, before the cache drop, so "First µs" doesn't include them.
        WarmUp(kind, data, all, uncached: false);
        if (dropCaches)
            ScenarioCommand.DropCaches();
        Measure(kind, data, all, dropCaches ? "cold" : "as found", uncached: false, queries);
        if (kind == StoreKind.RandomAccess && windows && !dropCaches)
            MeasureUncached(data, all, queries);
    }

    private static void MeasureBalancedProfiles(DataSet data, WhiteListFlatFileHash[] all, bool dropCaches, QuerySet queries)
    {
        foreach (var profile in new[] { ProfileStore.BalancedMapped, ProfileStore.BalancedMappedHint })
        {
            WarmUp(() => Profiles.Open(profile, data), all);
            if (dropCaches)
                ScenarioCommand.DropCaches();
            Measure(() => Profiles.Open(profile, data), profile.ToString(), dropCaches ? "cold" : "as found", all, queries);
        }
    }

    // The validator, then each restore: cold (the page cache dropped first), then warm.
    private static async Task RestoreRowsAsync(DataSet data)
    {
        foreach (var cache in new[] { "cold", "warm" })
        {
            if (cache == "cold")
                ScenarioCommand.DropCaches();
            Console.WriteLine($"| BinaryDayValidator | {cache} | {ScenarioCommand.Milliseconds(await TimeAsync(() => ValidateAsync(data)).ConfigureAwait(false))} |");
        }

        foreach (var archive in data.HasArchive ? new[] { true, false } : new[] { false })
        {
            foreach (var cache in new[] { "cold", "warm" })
            {
                if (cache == "cold")
                    ScenarioCommand.DropCaches();
                var label = archive ? "restore from .7z (OpenArchiveAsync)" : "restore from binary (OpenBinaryAsync)";
                Console.WriteLine($"| {label} | {cache} | {ScenarioCommand.Milliseconds(await TimeAsync(() => RestoreAsync(data, archive)).ConfigureAwait(false))} |");
            }
        }
    }

    // Opens the same kind of store, looks a few hashes up and disposes it, so the JIT has compiled the open, the lookup and the dispose
    // before the timed open. The timed open still reads the file cold after the cache drop.
    private static void WarmUp(StoreKind kind, DataSet data, WhiteListFlatFileHash[] hashes, bool uncached)
        => WarmUp(() => HashStores.Open(kind, data, uncached), hashes);

    private static void WarmUp(Func<IHashStore> open, WhiteListFlatFileHash[] hashes)
    {
        using var store = open();
        for (var i = 0; i < Math.Min(hashes.Length, 16); i++)
            _ = store.Find(hashes[i]);
    }

    private static void Measure(StoreKind kind, DataSet data, WhiteListFlatFileHash[] hashes, string cache, bool uncached, QuerySet queries)
        => Measure(() => HashStores.Open(kind, data, uncached), uncached ? kind + " (uncached)" : kind.ToString(), cache, hashes, queries);

    private static void Measure(Func<IHashStore> open, string label, string cache, WhiteListFlatFileHash[] hashes, QuerySet queries)
    {
        var stopwatch = Stopwatch.StartNew();
        using var store = open();
        var openTime = stopwatch.Elapsed;
        var first = Time(store, hashes);
        var warm = Time(store, hashes);
        Row(label, cache, openTime, first);
        Row(label, "warm", TimeSpan.Zero, warm);

        // The answers stay right, cold or not.
        Verifier.CheckStore(store, queries, label);
    }

    private static void MeasureUncached(DataSet data, WhiteListFlatFileHash[] hashes, QuerySet queries)
    {
#if NET
        WarmUp(StoreKind.RandomAccess, data, hashes, uncached: true);
        Measure(StoreKind.RandomAccess, data, hashes, "uncached", uncached: true, queries);
#else
        Console.WriteLine("| RandomAccess (uncached) | - | n/a: the uncached reads need .NET | | | | | | |");
#endif
    }

    private static long[] Time(IHashStore store, WhiteListFlatFileHash[] hashes)
    {
        var ticks = new long[hashes.Length];
        for (var i = 0; i < hashes.Length; i++)
        {
            var start = Stopwatch.GetTimestamp();
            _ = store.Find(hashes[i]);
            ticks[i] = Stopwatch.GetTimestamp() - start;
        }

        return ticks;
    }

    private static void Row(string store, string cache, TimeSpan open, long[] ticks)
    {
        var sorted = (long[])ticks.Clone();
        Array.Sort(sorted);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} |",
            store, cache, open == TimeSpan.Zero ? "" : ScenarioCommand.Milliseconds(open), ScenarioCommand.Microseconds(ticks[0]),
            ScenarioCommand.Microseconds(Percentile(sorted, 0.50)), ScenarioCommand.Microseconds(Percentile(sorted, 0.90)),
            ScenarioCommand.Microseconds(Percentile(sorted, 0.99)), ScenarioCommand.Microseconds(sorted[sorted.Length - 1]),
            ScenarioCommand.Microseconds(sorted.Average())));
    }

    private static double Percentile(long[] sorted, double p) => sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)];

    // Hits of both lists and misses in turn, so every row sees the same mix.
    private static IEnumerable<WhiteListFlatFileHash> Interleave(QuerySet queries)
    {
        for (var i = 0; ; i++)
        {
            if (i >= queries.ActiveHits.Length && i >= queries.ExemptHits.Length && i >= queries.Misses.Length)
                yield break;
            if (i < queries.ActiveHits.Length)
                yield return queries.ActiveHits[i];
            if (i < queries.ExemptHits.Length)
                yield return queries.ExemptHits[i];
            if (i < queries.Misses.Length)
                yield return queries.Misses[i];
        }
    }

    private static async Task<TimeSpan> TimeAsync(Func<Task> action)
    {
        var stopwatch = Stopwatch.StartNew();
        await action().ConfigureAwait(false);
        return stopwatch.Elapsed;
    }

    private static async Task ValidateAsync(DataSet data)
    {
        using var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
        Verifier.CheckDay(await BinaryDayValidator.ValidateAsync(file, data.Day, false, CancellationToken.None).ConfigureAwait(false), data, "the validator");
    }

    private static async Task RestoreAsync(DataSet data, bool archive)
    {
        var work = data.PrepareWorkDirectory("cold");
        using var http = new HttpClient();
        var client = new WhiteListFlatFileDownloadClient(http, new WhiteListFlatFileOptions { WorkDirectory = work });
        using var file = new FileStream(archive ? data.ArchivePath : data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
        var result = archive
            ? await client.OpenArchiveAsync(data.Day.ToPublicDate(), file).ConfigureAwait(false)
            : await client.OpenBinaryAsync(data.Day.ToPublicDate(), file).ConfigureAwait(false);
        Verifier.Expect(result.IsSuccess, "the restore failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        using var day = result.Value;
        Verifier.CheckDay(day, data, "the restore");
    }
}
