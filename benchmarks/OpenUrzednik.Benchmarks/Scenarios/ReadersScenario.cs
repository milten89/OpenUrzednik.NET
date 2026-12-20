using System.Diagnostics;
using System.Globalization;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;

namespace OpenUrzednik.Benchmarks.Scenarios;

/// <summary>
/// <c>scenario readers [--processes N] [--store kind|all] [--seconds S] [--prefault]</c>: N processes look the same day up at once,
/// per store; each process's working set against its private bytes shows what the page cache shares (the memory-mapped and
/// RandomAccess stores) and what each process holds alone (the in-memory store). On Linux the resident set's split and the
/// proportional set size are shown too.
/// </summary>
internal static class ReadersScenario
{
    internal static int Run(DataSet data, CommandOptions options)
    {
        var processes = options.GetInt("--processes", 4);
        var seconds = options.GetInt("--seconds", 5);
        var prefault = options.Has("--prefault");
        var stores = HashStores.ParseList(options.Get("--store", "all"));
        if (processes < 1)
            throw new UsageException("--processes is at least 1.");

        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
            "### Readers: {0} processes looking the same day up for {1} s{2}", processes, seconds, prefault ? ", the mapping prefaulted" : ""));
        Console.WriteLine();
        Console.WriteLine("| Store | Process | Working set MB | Private MB | WS - private MB | RssAnon MB | RssFile MB | PSS MB | Managed heap MB | Lookups/s |");
        Console.WriteLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        var failed = 0;
        foreach (var store in stores)
            failed |= RunStore(store, processes, seconds, prefault);

        Console.WriteLine();
        Console.WriteLine("Working set and private bytes: Process.WorkingSet64 and PrivateMemorySize64 of each child, sampled while all of them look up.");
        Console.WriteLine("On Windows, WS - private approximates the shared pages each process maps; RssAnon, RssFile and PSS (Linux) come from /proc.");
        Console.WriteLine();
        return failed;
    }

    private static int RunStore(StoreKind store, int count, int seconds, bool prefault)
    {
        var children = new List<Process>();
        try
        {
            for (var i = 0; i < count; i++)
            {
                var arguments = new List<string> { ScenarioCommand.ReaderCommand, "--store", store.ToString() };
                if (prefault)
                    arguments.Add("--prefault");
                children.Add(SelfProcess.Start(arguments));
            }

            if (children.Exists(child => ReadUntil(child, "READY") is null))
            {
                Console.WriteLine($"| {store} | - | FAILED: a reader exited before it was ready | | | | | | | |");
                return 1;
            }

            Thread.Sleep(TimeSpan.FromSeconds(seconds));
            var samples = children.Select(ProcessMemory.Of).ToList();
            // Closing stdin after STOP gives the child end-of-file too, so it stops even if the line arrives changed (on .NET Framework the
            // redirected writer can start with a UTF-8 byte order mark).
            foreach (var child in children)
            {
                child.StandardInput.WriteLine("STOP");
                child.StandardInput.Flush();
                child.StandardInput.Close();
            }

            long workingSet = 0;
            long privateBytes = 0;
            long pss = 0;
            for (var i = 0; i < children.Count; i++)
            {
                var stats = ReadUntil(children[i], "STATS");
                children[i].WaitForExit();
                var values = stats is null ? new Dictionary<string, string>() : SelfProcess.Values(stats);
                var sample = samples[i];
                workingSet += sample.WorkingSet;
                privateBytes += sample.Private;
                pss += Math.Max(0, sample.Pss);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9:N0} |",
                    store, i + 1, ProcessMemory.Megabytes(sample.WorkingSet), ProcessMemory.Megabytes(sample.Private),
                    ProcessMemory.Megabytes(sample.WorkingSet - sample.Private), ProcessMemory.Megabytes(sample.RssAnon),
                    ProcessMemory.Megabytes(sample.RssFile), ProcessMemory.Megabytes(sample.Pss),
                    ProcessMemory.Megabytes((long)SelfProcess.Number(values, "managed")), SelfProcess.Number(values, "lookupsPerSecond")));
            }

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "| {0} | **total** | **{1}** | **{2}** | | | | {3} | | |",
                store, ProcessMemory.Megabytes(workingSet), ProcessMemory.Megabytes(privateBytes), pss > 0 ? "**" + ProcessMemory.Megabytes(pss) + "**" : "n/a"));
            return 0;
        }
        finally
        {
            KillAll(children);
        }
    }

    // Stops every reader still running and releases each process handle.
    private static void KillAll(List<Process> children)
    {
        foreach (var child in children)
        {
            if (!child.HasExited)
                child.Kill();
            child.Dispose();
        }
    }

    private static string? ReadUntil(Process child, string prefix)
    {
        string? line;
        while ((line = child.StandardOutput.ReadLine()) is not null)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
                return line;
            Console.Error.WriteLine("  reader: " + line);
        }

        return null;
    }
}

/// <summary>
/// The readers scenario's child: opens one store, looks every known hash up once, says <c>READY</c>, then looks up until it reads
/// <c>STOP</c> and prints its <c>STATS</c>.
/// </summary>
internal static class ReaderProcess
{
    internal static int Run(CommandOptions options)
    {
        var kind = HashStores.Parse(options.Get("--store") ?? throw new UsageException("The reader needs --store."));
        var prefault = options.Has("--prefault");
        options.ThrowIfUnknown();
        var data = DataSet.OpenCurrent();
        var queries = QuerySet.Load(data.QueriesPath);
        var all = queries.ActiveHits.Concat(queries.ExemptHits).Concat(queries.Misses).ToArray();

        var stopwatch = Stopwatch.StartNew();
        using var store = HashStores.Open(kind, data);
        var openMs = stopwatch.Elapsed.TotalMilliseconds;
        if (prefault && store is MemoryMappedStore mapped)
            _ = mapped.Prefault();
        foreach (var hash in all)
            _ = store.Find(hash);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "READY openMs={0:F0}", openMs));

        var stop = false;
        var listener = new Thread(() =>
        {
            while (Console.ReadLine() is { } line)
            {
                if (line.TrimStart('﻿') == "STOP")
                    break;
            }

            Volatile.Write(ref stop, true);
        })
        { IsBackground = true };
        listener.Start();

        long lookups = 0;
        var next = 0;
        stopwatch.Restart();
        // A backstop: a reader never outlives the parent's measurement by more than a few minutes, even if no STOP arrives.
        var limit = TimeSpan.FromMinutes(10);
        while (!Volatile.Read(ref stop) && stopwatch.Elapsed < limit)
        {
            for (var i = 0; i < 256; i++)
            {
                _ = store.Find(all[next]);
                if (++next == all.Length)
                    next = 0;
            }

            lookups += 256;
        }

        var elapsed = stopwatch.Elapsed.TotalSeconds;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "STATS lookups={0} lookupsPerSecond={1:F0} managed={2} {3}",
            lookups, lookups / elapsed, GC.GetTotalMemory(false), ProcessMemory.Current().ToLine()));
        return 0;
    }
}
