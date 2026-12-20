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
    internal static Process Start(IEnumerable<string> arguments)
    {
        using var current = Process.GetCurrentProcess();
        var host = current.MainModule?.FileName ?? throw new InvalidOperationException("This process's executable isn't known.");
        var all = new List<string>();
        var name = Path.GetFileNameWithoutExtension(host);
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

    /// <summary>Parses <c>key=value key=value</c> after a line's first word.</summary>
    internal static Dictionary<string, string> Values(string line)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in line.Split(' '))
        {
            var separator = part.IndexOf('=');
            if (separator > 0)
                values[part.Substring(0, separator)] = part.Substring(separator + 1);
        }

        return values;
    }

    internal static double Number(IReadOnlyDictionary<string, string> values, string key)
        => values.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN;

    private static string Quote(string argument) => argument.IndexOf(' ') >= 0 ? "\"" + argument + "\"" : argument;
}
