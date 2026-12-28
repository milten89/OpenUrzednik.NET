using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Scenarios;

/// <summary>
/// <c>scenario end-to-end|readers|cold|all</c>: the measurements BenchmarkDotNet can't make, each printed as a Markdown table after an
/// environment block; <c>--out &lt;file&gt;</c> also writes it into a file, to keep it with a run.
/// </summary>
internal static class ScenarioCommand
{
    /// <summary>The hidden command of the readers scenario's child processes.</summary>
    internal const string ReaderCommand = "__reader";

    /// <summary>The hidden command of a measurement that runs in a fresh process of its own (its peak working set is its own).</summary>
    internal const string ChildCommand = "__scenario-child";

    internal static async Task<int> RunAsync(CommandOptions options)
    {
        // The tables use µs: UTF-8 also when the output is redirected into a file. Set before the tee below: setting it replaces
        // Console.Out.
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var path = options.Get("--out");
        if (path is null || (options.Positional.Count == 1 && options.Positional[0] is ChildCommand or ReaderCommand))
            return await RunScenarioAsync(options).ConfigureAwait(false);

        // The console keeps the output (an agent or a person watching the run sees it), and the file gets the same text.
        var console = Console.Out;
        using var file = new StreamWriter(path, append: false, new System.Text.UTF8Encoding(false));
        using var tee = new TeeWriter(console, file); // its Dispose leaves both writers open
        Console.SetOut(tee);
        try
        {
            return await RunScenarioAsync(options).ConfigureAwait(false);
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    private static async Task<int> RunScenarioAsync(CommandOptions options)
    {
        if (options.Positional.Count != 1)
            throw new UsageException("scenario needs one name: end-to-end, readers, cold, profiles, checks, integrity or all.");

        var name = options.Positional[0];


        // Every scenario's options, so `all` takes them together and a typo fails before anything runs.
        foreach (var option in new[] { "--source", "--runs", "--processes", "--store", "--seconds", "--prefault", "--drop-caches", "--lookups", "--cap", "--workers", "--mode", "--warmup", "--cold", "--variants", "--out", "--profile" })
            _ = options.Has(option);
        options.ThrowIfUnknown();
        var data = DataSet.OpenCurrent();
        switch (name)
        {
            case "end-to-end":
                PrintEnvironment(data, name);
                return await EndToEndScenario.RunAsync(data, options).ConfigureAwait(false);
            case "readers":
                PrintEnvironment(data, name);
                return ReadersScenario.Run(options);
            case "cold":
                PrintEnvironment(data, name);
                return await ColdScenario.RunAsync(data, options).ConfigureAwait(false);
            case "all":
                PrintEnvironment(data, name);
                var failed = await EndToEndScenario.RunAsync(data, options).ConfigureAwait(false);
                failed |= ReadersScenario.Run(options);
                failed |= await ColdScenario.RunAsync(data, options).ConfigureAwait(false);
                return failed;
            case "profiles":
                PrintEnvironment(data, name);
                return Alternatives.Profiles.ProfilesScenario.Run(data, options);
            case "checks":
                PrintEnvironment(data, name);
                return Alternatives.Checks.ChecksScenario.Run(options);
            case "integrity":
                PrintEnvironment(data, name);
                return Alternatives.Integrity.IntegrityScenario.Run(data, options);
            case ChildCommand:
                return await EndToEndScenario.RunChildAsync(data, options).ConfigureAwait(false);
            default:
                throw new UsageException($"Unknown scenario '{name}': end-to-end, readers, cold, profiles, checks, integrity or all.");
        }
    }

    internal static void PrintEnvironment(DataSet data, string scenario)
    {
        Console.WriteLine("## Scenario: " + scenario);
        Console.WriteLine();
        Console.WriteLine("- Date: " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
        Console.WriteLine("- OS: " + RuntimeInformation.OSDescription + " (" + RuntimeInformation.OSArchitecture + ")");
        Console.WriteLine("- Runtime: " + RuntimeInformation.FrameworkDescription + ", " + RuntimeInformation.ProcessArchitecture);
        Console.WriteLine("- Logical processors: " + Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
        Console.WriteLine("- Data set: " + data.Describe());
        Console.WriteLine("- Data folder: " + WithoutUserProfile(data.Directory));
        Console.WriteLine();
    }

    // The output is published (docs/benchmarks/): the user's home folder becomes ~, so no account name gets into it.
    private static string WithoutUserProfile(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length > 0 && path.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? string.Concat("~", path.AsSpan(home.Length)) : path;
    }

    internal static string Milliseconds(TimeSpan time) => time.TotalMilliseconds.ToString("N1", CultureInfo.InvariantCulture);

    internal static string Microseconds(double ticks) => (ticks * 1e6 / Stopwatch.Frequency).ToString("N1", CultureInfo.InvariantCulture);

    /// <summary>Drops Linux's page cache (<c>sync; echo 3 &gt; /proc/sys/vm/drop_caches</c> through <c>sudo -n</c>).</summary>
    internal static void DropCaches()
    {
        if (!File.Exists("/proc/sys/vm/drop_caches"))
            throw new UsageException("--drop-caches needs Linux (run it in WSL 2); on Windows the cold scenario uses uncached reads instead.");

        var start = new ProcessStartInfo("sudo", "-n sh -c \"sync; echo 3 > /proc/sys/vm/drop_caches\"")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("sudo didn't start.");
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Dropping the page cache failed (it needs passwordless sudo for that command): " + error);
    }
}

/// <summary>Writes every character to two writers: the console and the <c>--out</c> file.</summary>
internal sealed class TeeWriter(TextWriter first, TextWriter second) : TextWriter
{
    public override System.Text.Encoding Encoding => first.Encoding;

    public override void Write(char value)
    {
        first.Write(value);
        second.Write(value);
    }

    public override void Write(char[] buffer, int index, int count)
    {
        first.Write(buffer, index, count);
        second.Write(buffer, index, count);
    }

    public override void Write(string? value)
    {
        first.Write(value);
        second.Write(value);
    }

    public override void Flush()
    {
        first.Flush();
        second.Flush();
    }
}
