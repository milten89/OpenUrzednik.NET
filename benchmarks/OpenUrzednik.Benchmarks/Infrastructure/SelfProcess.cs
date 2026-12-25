using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// Starts another copy of this executable (the scenarios' child processes), with redirected input and output and this process's
/// environment, so they read the same data set. Works for the app host, <c>dotnet &lt;dll&gt;</c> and .NET Framework.
/// </summary>
internal static class SelfProcess
{
    /// <summary>
    /// Starts the child. With <paramref name="wrapper"/> (a command and its arguments, such as <c>systemd-run … --scope</c>) the child
    /// runs through it: <c>wrapper… host [dll] arguments…</c>.
    /// </summary>
    internal static Process Start(IEnumerable<string> arguments, IReadOnlyList<string>? wrapper = null)
    {
        using var current = Process.GetCurrentProcess();
        var host = current.MainModule?.FileName ?? throw new InvalidOperationException("This process's executable isn't known.");
        var all = new List<string>();
        var name = Path.GetFileNameWithoutExtension(host);
        if (wrapper is { Count: > 0 })
        {
            all.AddRange(wrapper.Skip(1));
            all.Add(host);
            host = wrapper[0];
        }

        if (string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase))
            all.Add(Assembly.GetEntryAssembly()!.Location);
        all.AddRange(arguments);

        var start = new ProcessStartInfo(host)
        {
            Arguments = string.Join(" ", all.Select(Quote)),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        var process = Process.Start(start) ?? throw new InvalidOperationException("The child process didn't start.");

        // The child's errors (an exception's stack trace) reach this process's error output, marked as the child's.
        process.ErrorDataReceived += static (_, e) =>
        {
            if (e.Data is not null)
                Console.Error.WriteLine("  child: " + e.Data);
        };
        process.BeginErrorReadLine();
        return process;
    }

    /// <summary>
    /// The line a child waits for on its input before it does any work, so the parent can put it under a memory cap first
    /// (<see cref="MemoryCap"/>; a Job Object doesn't count what a process committed before it joined).
    /// </summary>
    internal const string GoLine = "go";

    /// <summary>
    /// In a child: waits for <see cref="GoLine"/>. The end of the input without it means the parent died or failed before the cap
    /// applied, so the child stops instead of running its workload uncapped.
    /// </summary>
    internal static void WaitForGo()
    {
        // Ends with: a parent's input writer may put a byte order mark first (.NET Framework's does), read here in another code page.
        var line = Console.In.ReadLine();
        if (line is null)
            throw new InvalidOperationException("The child's input ended before '" + GoLine + "': the parent is gone, nothing ran.");
        if (!line.EndsWith(GoLine, StringComparison.Ordinal))
            throw new InvalidOperationException("The child expected '" + GoLine + "' on its input, not '" + line + "'.");
    }

    /// <summary>Parses <c>key=value key=value</c> after a line's first word.</summary>
    internal static Dictionary<string, string> Values(string line)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in line.Split(' '))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
                values[part.Substring(0, separator)] = part.Substring(separator + 1);
        }

        return values;
    }

    internal static double Number(IReadOnlyDictionary<string, string> values, string key)
        => values.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;

    private static string Quote(string argument) => argument.Contains(' ', StringComparison.Ordinal) ? "\"" + argument + "\"" : argument;
}
