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
        var script = new StringBuilder("$ErrorActionPreference = 'SilentlyContinue'\n")
            .Append("$s = Get-MpComputerStatus; if ($s) { 'rtp=' + $s.RealTimeProtectionEnabled }\n")
            .Append("$p = Get-MpPreference; if ($p) { 'mp=ok'; foreach ($e in $p.ExclusionPath) { 'excl=' + $e } }\n");
        if (letter != '\0')
        {
            script.Append("$d = Get-Partition -DriveLetter ").Append(letter)
                .Append(" | Get-Disk; if ($d) { 'disk=' + $d.FriendlyName + ', ' + $d.BusType + ', ' + [math]::Round($d.Size / 1e9, 1) + ' GB' }\n");
        }

        return script.ToString();
    }

    private static List<string> RunPowerShell(string script)
    {
        var start = new ProcessStartInfo(Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)))
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            using var process = Process.Start(start);
            if (process is null)
                return [];
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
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
        return exclusions.Find(exclusion => IsUnder(directory, exclusion)) is { } match ? "yes (" + match + ")" : "no";
    }

    private static bool IsUnder(string directory, string exclusion)
    {
        var parent = exclusion.TrimEnd('\\', '/') + "\\";
        return (directory.TrimEnd('\\', '/') + "\\").StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Value(List<string> output, string prefix)
        => output.Find(line => line.StartsWith(prefix, StringComparison.Ordinal))?.Substring(prefix.Length);
}
