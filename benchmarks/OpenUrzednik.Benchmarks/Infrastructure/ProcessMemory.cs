using System.Diagnostics;
using System.Globalization;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// A process's memory at one moment: the working set (resident pages, shared ones included), private bytes, the peak working set,
/// and on Linux the split of the resident set from <c>/proc/&lt;pid&gt;/status</c> (anonymous, file-backed, shared memory) and the
/// proportional set size from <c>smaps_rollup</c> (shared pages divided among the processes mapping them).
/// </summary>
internal sealed class ProcessMemory
{
    internal long WorkingSet { get; private set; }

    internal long Private { get; private set; }

    internal long PeakWorkingSet { get; private set; }

    /// <summary>Linux only (else -1): resident anonymous memory, the process's own.</summary>
    internal long RssAnon { get; private set; } = -1;

    /// <summary>Linux only (else -1): resident file-backed pages (mapped files, the page cache shared with others).</summary>
    internal long RssFile { get; private set; } = -1;

    /// <summary>Linux only (else -1): proportional set size.</summary>
    internal long Pss { get; private set; } = -1;

    internal static ProcessMemory Of(Process process)
    {
        process.Refresh();
        var memory = new ProcessMemory
        {
            WorkingSet = process.WorkingSet64,
            Private = process.PrivateMemorySize64,
            PeakWorkingSet = process.PeakWorkingSet64,
        };
        memory.ReadLinux(process.Id);
        return memory;
    }

    internal static ProcessMemory Current()
    {
        using var process = Process.GetCurrentProcess();
        return Of(process);
    }

    /// <summary>Parses the line <see cref="ToLine"/> wrote.</summary>
    internal static ProcessMemory Parse(IReadOnlyDictionary<string, string> values)
        => new()
        {
            WorkingSet = Get(values, "ws"),
            Private = Get(values, "private"),
            PeakWorkingSet = Get(values, "peak"),
            RssAnon = Get(values, "rssAnon"),
            RssFile = Get(values, "rssFile"),
            Pss = Get(values, "pss"),
        };

    internal string ToLine()
        => string.Format(CultureInfo.InvariantCulture, "ws={0} private={1} peak={2} rssAnon={3} rssFile={4} pss={5}",
            WorkingSet, Private, PeakWorkingSet, RssAnon, RssFile, Pss);

    internal static string Megabytes(long bytes) => bytes < 0 ? "n/a" : (bytes / 1e6).ToString("N1", CultureInfo.InvariantCulture);

    private static long Get(IReadOnlyDictionary<string, string> values, string key)
        => values.TryGetValue(key, out var text) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : -1;

    private void ReadLinux(int pid)
    {
        var status = "/proc/" + pid.ToString(CultureInfo.InvariantCulture) + "/status";
        if (!File.Exists(status))
            return;

        try
        {
            foreach (var line in File.ReadAllLines(status))
            {
                if (line.StartsWith("RssAnon:", StringComparison.Ordinal))
                    RssAnon = Kilobytes(line);
                else if (line.StartsWith("RssFile:", StringComparison.Ordinal))
                    RssFile = Kilobytes(line);
            }

            var rollup = "/proc/" + pid.ToString(CultureInfo.InvariantCulture) + "/smaps_rollup";
            if (File.Exists(rollup))
            {
                foreach (var line in File.ReadAllLines(rollup))
                {
                    if (line.StartsWith("Pss:", StringComparison.Ordinal))
                        Pss = Kilobytes(line);
                }
            }
        }
        catch (IOException)
        {
            // The process exited between the samples.
        }
        catch (UnauthorizedAccessException)
        {
            // Another user's process.
        }
    }

    // "RssAnon:     12345 kB"
    private static long Kilobytes(string line)
    {
        var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kilobytes) ? kilobytes * 1024 : -1;
    }
}
