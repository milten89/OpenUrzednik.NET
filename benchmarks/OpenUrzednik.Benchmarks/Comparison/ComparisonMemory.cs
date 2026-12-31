using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Comparison;

/// <summary>
/// <c>memory [--out file]</c> of the library comparison (#465): what BenchmarkDotNet doesn't measure, the peak working set and the
/// store's size on disk, for each variant of a side (the package's profiles, the other library's one way). A first child process prepares
/// the day into an empty folder; a second opens the store the first left there and checks every pair of <c>comparison.txt</c> once and
/// the <c>CheckMany</c> batch once. Each child reports the step's time, its peak working set, private bytes at the end, the bytes it allocated
/// (on .NET) and the size of the store folder. The parent serves the archive over loopback, so its bytes aren't in a child's memory, and
/// prints one Markdown table.
/// </summary>
internal static class ComparisonMemory
{
    internal const string Command = "memory";
    internal const string ChildCommand = "memory-child";

    private const string PrepareStep = "prepare";
    private const string CheckStep = "check";
    private const string ResultPrefix = "result ";
    private const string FolderPrefix = "memory-";

    /// <summary>The parent: one prepare child and one check child per variant, then the table (also into <paramref name="outPath"/>).</summary>
    internal static int Run(string side, IReadOnlyList<string> variants, string? outPath)
    {
        var data = DataSet.OpenCurrent();
        if (!data.HasArchive)
            throw new InvalidOperationException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");
        _ = ComparisonSet.Read(data);
        data.DeleteLeftoverWorkFolders(FolderPrefix);

        var text = new StringBuilder();
        text.Append("### ").Append(side).Append(": memory and disk (#465)\n\n")
            .Append(FormattableString.Invariant($"{data.Describe()}; {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}, {Environment.ProcessorCount} logical processors\n\n"))
            .Append("| Variant | Step | Seconds | Peak working set MB | Private MB | Allocated MB | Store MB |\n")
            .Append("|---|---|---:|---:|---:|---:|---:|\n");
        using (var server = new LocalFileServer(File.ReadAllBytes(data.ArchivePath)))
        {
            foreach (var variant in variants)
            {
                var folder = Path.Join(data.WorkDirectory, FolderPrefix + Guid.NewGuid().ToString("N"));
                try
                {
                    Row(text, variant, PrepareStep, Child([ChildCommand, PrepareStep, variant, folder, server.PayloadAddress.AbsoluteUri]));
                    Row(text, variant, CheckStep, Child([ChildCommand, CheckStep, variant, folder]));
                }
                finally
                {
                    if (Directory.Exists(folder))
                        Directory.Delete(folder, recursive: true);
                }
            }
        }

        Console.Write(text.ToString());
        if (outPath is not null)
            File.WriteAllText(outPath, text.ToString(), new UTF8Encoding(false));
        return 0;
    }

    /// <summary>
    /// A child: <c>prepare variant folder payload</c> runs <paramref name="prepare"/>, <c>check variant folder</c> runs
    /// <paramref name="check"/>; each returns the store folder it leaves. Prints the result line the parent reads.
    /// </summary>
    internal static int RunChild(IReadOnlyList<string> args, Func<string, string, Uri, DataSet, string> prepare, Func<string, string, DataSet, string> check)
    {
        if (args.Count < 3 || (args[0] == PrepareStep && args.Count < 4))
            throw new UsageException(ChildCommand + " takes prepare <variant> <folder> <payload> or check <variant> <folder>.");

        var data = DataSet.OpenCurrent();
        var stopwatch = Stopwatch.StartNew();
        var store = args[0] switch
        {
            PrepareStep => prepare(args[1], args[2], new Uri(args[3]), data),
            CheckStep => check(args[1], args[2], data),
            _ => throw new UsageException(ChildCommand + " takes prepare or check, not " + args[0] + "."),
        };
        var seconds = stopwatch.Elapsed.TotalSeconds;
        var memory = ProcessMemory.Current();
        Console.WriteLine(ResultPrefix + string.Format(CultureInfo.InvariantCulture, "seconds={0:F2} peak={1} private={2} allocated={3} store={4}",
            seconds, memory.PeakWorkingSet, memory.Private, Allocated(), SizeOf(store)));
        return 0;
    }

    private static Dictionary<string, string> Child(IEnumerable<string> arguments)
    {
        using var child = SelfProcess.Start(arguments);
        child.StandardInput.Close();
        var output = child.StandardOutput.ReadToEnd();
        child.WaitForExit();
        var line = output.Split('\n').Select(static l => l.Trim()).LastOrDefault(static l => l.StartsWith(ResultPrefix, StringComparison.Ordinal));
        if (child.ExitCode != 0 || line is null)
            throw new InvalidOperationException(FormattableString.Invariant($"A {ChildCommand} process failed (exit code {child.ExitCode}): {output}"));
        return SelfProcess.Values(line);
    }

    private static void Row(StringBuilder text, string variant, string step, Dictionary<string, string> values)
        => text.Append("| ").Append(variant).Append(" | ").Append(step)
            .Append(" | ").Append(SelfProcess.Number(values, "seconds").ToString("N1", CultureInfo.InvariantCulture))
            .Append(" | ").Append(Megabytes(values, "peak"))
            .Append(" | ").Append(Megabytes(values, "private"))
            .Append(" | ").Append(Megabytes(values, "allocated"))
            .Append(" | ").Append(Megabytes(values, "store"))
            .Append(" |\n");

    private static string Megabytes(Dictionary<string, string> values, string key)
        => ProcessMemory.Megabytes(values.TryGetValue(key, out var value) ? long.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : -1);

    // Bytes the process allocated on the managed heap; .NET Framework can't tell (-1, shown as n/a).
#if NET
    private static long Allocated() => GC.GetTotalAllocatedBytes(precise: true);
#else
    private static long Allocated() => -1;
#endif

    private static long SizeOf(string directory)
        => Directory.Exists(directory) ? new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories).Sum(static file => file.Length) : -1;
}
