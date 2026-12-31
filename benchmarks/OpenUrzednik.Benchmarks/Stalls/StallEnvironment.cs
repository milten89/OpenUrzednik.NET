using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>
/// What the write-stall logs record about the machine (#548): the volume of the written files (file system, free and total space),
/// the disk under it (model, bus, capacity) and Microsoft Defender (real-time protection, and whether the folder is excluded). The disk
/// and Defender come from PowerShell's Storage and Defender cmdlets (<c>Get-Partition</c>, <c>Get-Disk</c>,
/// <c>Get-MpComputerStatus</c>, <c>Get-MpPreference</c>); Windows shows Defender's exclusions to administrators only, so a run that
/// isn't elevated logs the exclusion as unknown.
/// </summary>
internal static class StallEnvironment
{
    private const string Unknown = "unknown";

    /// <summary>The header lines (without the <c>#</c>) for the folder the files are written to.</summary>
    internal static IReadOnlyList<string> Describe(string directory)
    {
        var full = Path.GetFullPath(directory);
        var lines = new List<string> { "volume: " + DescribeVolume(full) };
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            lines.Add("disk: " + Unknown + " (not Windows)");
            lines.Add("defender: " + Unknown + " (not Windows)");
            return lines;
        }

        var root = Path.GetPathRoot(full) ?? "";
        var letter = root.Length >= 2 && root[1] == ':' && char.IsLetter(root[0]) ? char.ToUpperInvariant(root[0]) : '\0';
        var output = RunPowerShell(Script(letter));
        lines.Add("disk: " + DescribeDisk(output));
        lines.Add("defender: " + DescribeDefender(output, full));
        return lines;
    }

    /// <summary>The free space of the folder's volume in GB (10^9 bytes), or <see cref="double.NaN"/>.</summary>
    internal static double FreeGigabytes(string directory)
    {
        var drive = Drive(directory);
        return drive is null ? double.NaN : drive.AvailableFreeSpace / 1e9;
    }

    private static string DescribeVolume(string directory)
    {
        var drive = Drive(directory);
        return drive is null
            ? Unknown
            : string.Format(CultureInfo.InvariantCulture, "{0} {1}, {2:N1} GB free of {3:N1} GB", drive.Name, drive.DriveFormat,
                drive.AvailableFreeSpace / 1e9, drive.TotalSize / 1e9);
    }

    private static DriveInfo? Drive(string directory)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(directory));
        if (string.IsNullOrEmpty(root))
            return null;
        try
        {
            var drive = new DriveInfo(root);
            return drive.IsReady ? drive : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // One value per line, "name=value"; nothing for what a cmdlet can't tell.
    private static string Script(char letter)
    {
        var script = new StringBuilder("$ErrorActionPreference = 'SilentlyContinue'\n$ProgressPreference = 'SilentlyContinue'\n")
            .Append("$s = Get-MpComputerStatus; if ($s) { 'rtp=' + $s.RealTimeProtectionEnabled }\n")
            .Append("$p = Get-MpPreference; if ($p) { 'mp=ok'; foreach ($e in $p.ExclusionPath) { 'excl=' + $e } }\n");
        if (letter != '\0')
        {
            script.Append("$d = Get-Partition -DriveLetter ").Append(letter)
                .Append(" | Get-Disk; if ($d) { 'disk=' + $d.FriendlyName + ', ' + $d.BusType + ', ' + [math]::Round($d.Size / 1e9, 1) + ' GB' }\n");
        }

        return script.ToString();
    }

    // The script turns progress off, and standard error is redirected as well, so no progress record reaches the console as CLIXML;
    // standard error is printed only when the script fails. One stream is read through events and the other to its end, so neither
    // process waits for the other to empty a full pipe; WaitForExit() then waits for the events' last line.
    private static List<string> RunPowerShell(string script)
    {
        var start = new ProcessStartInfo(Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var errors = new StringBuilder();
        try
        {
            using var process = new Process { StartInfo = start };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null)
                    return;
                lock (errors)
                    errors.AppendLine(e.Data);
            };
            process.Start();
            process.BeginErrorReadLine();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                lock (errors)
                    Console.Error.WriteLine("powershell.exe exited with code " + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ":\n" + errors);
            }

            return output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        catch (Win32Exception)
        {
            return [];
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }

    private static string DescribeDisk(List<string> output)
        => Value(output, "disk=") is { Length: > 0 } disk ? disk : Unknown;

    private static string DescribeDefender(List<string> output, string directory)
    {
        var protection = Value(output, "rtp=") switch
        {
            "True" => "real-time protection on",
            "False" => "real-time protection off",
            _ => "real-time protection " + Unknown,
        };
        var exclusions = output.Where(line => line.StartsWith("excl=", StringComparison.Ordinal)).Select(line => line.Substring(5)).ToList();
        return protection + "; folder excluded: " + Excluded(output, exclusions, directory);
    }

    private static string Excluded(List<string> output, List<string> exclusions, string directory)
    {
        if (exclusions.Exists(exclusion => exclusion.StartsWith("N/A", StringComparison.Ordinal)))
            return Unknown + " (Windows shows Defender's exclusions to administrators only)";
        if (!output.Contains("mp=ok"))
            return Unknown + " (Get-MpPreference gave nothing)";
        return exclusions.Find(exclusion => IsUnder(directory, exclusion)) is { } match ? "yes (" + DisplayPath(match) + ")" : "no";
    }

    /// <summary>
    /// <paramref name="path"/> for a log's header: a path under the local application data folder starts with <c>%LOCALAPPDATA%</c>
    /// instead of that folder, so a published log names no user's profile folder; any other path stays as it is.
    /// </summary>
    internal static string DisplayPath(string path)
    {
        const string variable = "%LOCALAPPDATA%";
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).TrimEnd('\\', '/');
        var full = Path.GetFullPath(path);
        if (local.Length == 0 || !full.StartsWith(local, StringComparison.OrdinalIgnoreCase))
            return path;
        if (full.Length == local.Length)
            return variable;
        return full[local.Length] is '\\' or '/'
            ? new StringBuilder(variable).Append(full, local.Length, full.Length - local.Length).ToString()
            : path;
    }

    private static bool IsUnder(string directory, string exclusion)
    {
        var parent = exclusion.TrimEnd('\\', '/') + "\\";
        return (directory.TrimEnd('\\', '/') + "\\").StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Value(List<string> output, string prefix)
        => output.Find(line => line.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length);
}
