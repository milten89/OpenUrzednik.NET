using System.Diagnostics;
using System.Runtime.InteropServices;

using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Prepare;

/// <summary>
/// Finds and runs 7-Zip to build the synthetic day's archive with the ministry's switches (ADR-0024): <c>a -t7z -m0=LZMA2 -md=32m
/// -ms=on -mhc=on</c>, the JSON and its <c>.sha512sum</c> at the archive's root. <c>OUN_BENCH_7Z</c>, then <c>7z</c>, <c>7zz</c> or
/// <c>7za</c> on <c>PATH</c>, then the default Windows install.
/// </summary>
internal static class SevenZip
{
    internal static readonly string[] Switches = ["-t7z", "-m0=LZMA2", "-md=32m", "-ms=on", "-mhc=on"];

    internal static string? Find()
    {
        var configured = Environment.GetEnvironmentVariable("OUN_BENCH_7Z");
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? configured : null;

        var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator).Where(directory => directory.Length != 0))
        {
            foreach (var name in new[] { "7z", "7zz", "7za" })
            {
                var candidate = Path.Join(directory.Trim('"'), windows ? name + ".exe" : name);
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        if (windows)
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var installed = Path.Join(programFiles, "7-Zip", "7z.exe");
            if (File.Exists(installed))
                return installed;
        }

        return null;
    }

    /// <summary>Creates <paramref name="archiveName"/> in <paramref name="directory"/> from files there, in the given order.</summary>
    internal static void Create(string sevenZip, string directory, string archiveName, params string[] entries)
    {
        PathUtil.DeleteQuietly(Path.Join(directory, archiveName));
        var start = new ProcessStartInfo(sevenZip)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var arguments = new List<string> { "a" };
        arguments.AddRange(Switches);
        arguments.Add("-bd");
        arguments.Add("-y");
        arguments.Add(archiveName);
        arguments.AddRange(entries);
        start.Arguments = string.Join(" ", arguments.Select(Quote));

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{sevenZip} didn't start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException(FormattableString.Invariant($"7-Zip failed with exit code {process.ExitCode}: {error}{output.Result}"));
    }

    private static string Quote(string argument) => argument.Contains(' ', StringComparison.Ordinal) ? "\"" + argument + "\"" : argument;
}
