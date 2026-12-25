using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// <c>--cap none,64,128,256</c> (MiB; #464): runs a scenario's child processes under a memory cap, never the parent. Windows: a Job Object
/// per child with a commit limit and a working-set maximum (<see cref="JobObject"/>). Linux: a cgroup v2 with <c>memory.max</c> and
/// <c>memory.swap.max=0</c>, through <c>systemd-run --user --scope</c> or, without a user manager, a cgroup made with <c>sudo -n</c>
/// in <c>/sys/fs/cgroup</c>. A cgroup charges the page cache the child faults in too; a Job Object's commit limit doesn't count
/// mapped file pages, hence its working-set maximum.
/// </summary>
internal static class MemoryCap
{
    /// <summary>
    /// The caps of <c>--cap</c> in megabytes, <c>null</c> for none. Without the option: one uncapped run. A list without <c>none</c>
    /// runs uncapped first, so every capped row has its uncapped one to compare with.
    /// </summary>
    internal static List<long?> Parse(string? text)
    {
        var caps = new List<long?>();
        if (string.IsNullOrWhiteSpace(text))
        {
            caps.Add(null);
            return caps;
        }

        foreach (var value in text!.Split([','], StringSplitOptions.RemoveEmptyEntries).Select(static part => part.Trim()))
        {
            if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
                caps.Add(null);
            else if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var megabytes) && megabytes >= 16)
                caps.Add(megabytes);
            else
                throw new UsageException($"--cap takes megabytes (16 or more) or none, separated by commas, not '{value}'.");
        }

        if (!caps.Contains(null))
            caps.Insert(0, null);
        return caps;
    }

    /// <summary>The cap as the tables show it: <c>--cap 64</c> is 64 MiB, 67.1 MB in the tables' megabytes (10^6 bytes).</summary>
    internal static string Describe(long? cap)
        => cap is { } megabytes
            ? megabytes.ToString(CultureInfo.InvariantCulture) + " MiB (" + ProcessMemory.Megabytes(megabytes * 1024 * 1024) + " MB)"
            : "none";

    /// <summary>
    /// Starts a child (<see cref="SelfProcess.Start"/>), puts it under <paramref name="cap"/>, then sends it the go line. Throws
    /// <see cref="InvalidOperationException"/> when no cap mechanism works here.
    /// </summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "The process and the job go to the returned CappedChild; when that fails, Abandon disposes them.")]
    internal static CappedChild Start(IEnumerable<string> arguments, long? cap)
    {
        if (cap is not { } megabytes)
            return CappedChild.Started(SelfProcess.Start(arguments), null, "none", null);

        var bytes = megabytes * 1024 * 1024;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var process = SelfProcess.Start(arguments);
            JobObject? job = null;
            try
            {
                job = JobObject.Create(bytes, out var mechanism);
                job.Assign(process, bytes, ref mechanism);
                return CappedChild.Started(process, job, mechanism, null);
            }
            catch (InvalidOperationException)
            {
                Abandon(process, job);
                throw;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // process.Handle in Assign throws this when the child is already gone.
                Abandon(process, job);
                throw;
            }
        }

        return LinuxCgroup.Start(arguments, megabytes);
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "Abandon disposes what the caller created and couldn't hand to a CappedChild.")]
    private static void Abandon(Process process, JobObject? job)
    {
        job?.Dispose();
        Kill(process);
        process.Dispose();
    }

    internal static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill();
        }
        catch (InvalidOperationException)
        {
            // It exited in between.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // It is exiting.
        }
    }

    /// <summary>Runs a short command and returns its exit code and output (both streams).</summary>
    internal static (int ExitCode, string Output) RunQuiet(string file, string arguments)
    {
        var start = new ProcessStartInfo(file, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException(file + " didn't start.");
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, (output + error.Result).Trim());
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            return (-1, file + ": " + exception.Message);
        }
    }

    /// <summary>A cgroup v2 under Linux (WSL 2 included).</summary>
    private static class LinuxCgroup
    {
        private static string? Probed;

        [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP001:Dispose created", Justification = "The child process goes to the returned CappedChild; when that fails, the finally block disposes it.")]
        internal static CappedChild Start(IEnumerable<string> arguments, long megabytes)
        {
            var how = Probe();
            var limit = megabytes.ToString(CultureInfo.InvariantCulture) + "M";
            if (how == "systemd-run")
            {
                // The scope's process is the child itself (systemd-run moves itself into the scope, then executes the command).
                var wrapper = new[] { "systemd-run", "--user", "--scope", "--quiet", "-p", "MemoryMax=" + limit, "-p", "MemorySwapMax=0" };
                var process = SelfProcess.Start(arguments, wrapper);
                return CappedChild.Started(process, null, "cgroup v2 through systemd-run --user --scope: MemoryMax=" + limit + ", MemorySwapMax=0", null);
            }

            var group = "/sys/fs/cgroup/oun-bench-" + CurrentPid() + "-" + megabytes.ToString(CultureInfo.InvariantCulture);
            var bytes = (megabytes * 1024 * 1024).ToString(CultureInfo.InvariantCulture);
            var (code, output) = RunQuiet("sudo", "-n sh -c \"mkdir -p " + group + " && echo " + bytes + " > " + group + "/memory.max && (echo 0 > " + group
                + "/memory.swap.max 2>/dev/null || true)\"");
            if (code != 0)
                throw new InvalidOperationException("Making the cgroup " + group + " failed: " + output);
            var swap = File.Exists(group + "/memory.swap.max") ? ", memory.swap.max=0" : " (no memory.swap.max: swap accounting is off)";
            // codeql[cs/missed-using-statement] The child goes to the returned CappedChild, which disposes it; the finally block disposes it only when the hand-over failed.
            Process child;
            try
            {
                child = SelfProcess.Start(arguments);
            }
            catch (InvalidOperationException)
            {
                RunQuiet("sudo", "-n rmdir " + group);
                throw;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                RunQuiet("sudo", "-n rmdir " + group);
                throw;
            }

            var handedOver = false;
            try
            {
                (code, output) = RunQuiet("sudo", "-n sh -c \"echo " + child.Id.ToString(CultureInfo.InvariantCulture) + " > " + group + "/cgroup.procs\"");
                if (code != 0)
                    throw new InvalidOperationException("Moving the child into " + group + " failed: " + output);

                var started = CappedChild.Started(child, null, "cgroup v2 made with sudo -n: memory.max=" + limit + swap, group);
                handedOver = true;
                return started;
            }
            finally
            {
                if (!handedOver)
                {
                    Kill(child);
                    child.Dispose();
                    RunQuiet("sudo", "-n rmdir " + group);
                }
            }
        }

        // systemd-run when a user manager runs (WSL 2 with systemd=true), else a cgroup made through sudo -n; checked once.
        private static string Probe()
        {
            if (Probed is not null)
                return Probed;
            if (!File.Exists("/sys/fs/cgroup/cgroup.controllers"))
                throw new InvalidOperationException("--cap needs cgroup v2 (/sys/fs/cgroup/cgroup.controllers is missing).");

            var (code, systemdOutput) = RunQuiet("systemd-run", "--user --scope --quiet -p MemoryMax=64M -p MemorySwapMax=0 true");
            if (code == 0)
                return Probed = "systemd-run";

            var (sudoCode, sudoOutput) = RunQuiet("sudo", "-n sh -c \"grep -qw memory /sys/fs/cgroup/cgroup.controllers && (grep -qw memory "
                + "/sys/fs/cgroup/cgroup.subtree_control || echo +memory > /sys/fs/cgroup/cgroup.subtree_control)\"");
            if (sudoCode == 0)
                return Probed = "sudo";

            throw new InvalidOperationException("--cap found no way to make a memory cgroup. systemd-run --user --scope said: " + systemdOutput
                + "; sudo -n (for /sys/fs/cgroup) said: " + sudoOutput + ". Enable systemd in WSL 2 (/etc/wsl.conf: [boot] systemd=true) or allow "
                + "passwordless sudo for sh.");
        }

        private static string CurrentPid()
        {
            using var current = Process.GetCurrentProcess();
            return current.Id.ToString(CultureInfo.InvariantCulture);
        }
    }
}

/// <summary>A child process under a memory cap (or none), told to go; <see cref="Finish"/> waits for it and says how it ended.</summary>
internal sealed class CappedChild : IDisposable
{
    private readonly JobObject? _job;
    private readonly string? _cgroup;
    private Task<string>? _output;

    private CappedChild(Process process, JobObject? job, string mechanism, string? cgroup)
    {
        Process = process;
        _job = job;
        Mechanism = mechanism;
        _cgroup = cgroup;
    }

    internal Process Process { get; }

    /// <summary>How the cap applies (the Job Object's limits, the cgroup's), or <c>none</c>.</summary>
    internal string Mechanism { get; }

    internal static CappedChild Started(Process process, JobObject? job, string mechanism, string? cgroup)
    {
        var child = new CappedChild(process, job, mechanism, cgroup);
        child._output = process.StandardOutput.ReadToEndAsync();
        try
        {
            // The bytes alone: the input's writer would put a byte order mark first on .NET Framework.
            var go = System.Text.Encoding.ASCII.GetBytes(SelfProcess.GoLine + "\n");
            process.StandardInput.BaseStream.Write(go, 0, go.Length);
            process.StandardInput.BaseStream.Flush();
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The child exited before it read the line: Finish reports its exit code.
        }

        return child;
    }

    /// <summary>Waits up to <paramref name="timeout"/>, kills the child after it, and returns its output lines and how it ended.</summary>
    internal ChildOutcome Finish(TimeSpan timeout)
    {
        var timedOut = !Process.WaitForExit((int)Math.Min(int.MaxValue, timeout.TotalMilliseconds));
        if (timedOut)
        {
            MemoryCap.Kill(Process);
            Process.WaitForExit();
        }
        else
        {
            // The parameterless wait also waits for the redirected streams to reach their end.
            Process.WaitForExit();
        }

        var lines = _output!.Result.Split(['\n'], StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r')).ToList();
        var exitCode = Process.ExitCode;
        var jobPeak = _job?.PeakProcessCommit() ?? -1;
        var oomKills = OomKills();
        return new ChildOutcome(lines, exitCode, timedOut, jobPeak, Classify(exitCode, timedOut, jobPeak, oomKills));
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "CappedChild owns the process and the job that Started hands it.")]
    public void Dispose()
    {
        MemoryCap.Kill(Process);
        Process.Dispose();
        _job?.Dispose();
        if (_cgroup is not null)
            MemoryCap.RunQuiet("sudo", "-n rmdir " + _cgroup);
    }

    private long OomKills()
    {
        if (_cgroup is null)
            return -1;
        try
        {
            foreach (var line in File.ReadAllLines(_cgroup + "/memory.events"))
            {
                if (line.StartsWith("oom_kill ", StringComparison.Ordinal))
                    return long.Parse(line.AsSpan(9), NumberStyles.None, CultureInfo.InvariantCulture);
            }
        }
        catch (IOException)
        {
            // The cgroup is gone.
        }
        catch (UnauthorizedAccessException)
        {
            // Not readable without root.
        }

        return -1;
    }

    private string Classify(int exitCode, bool timedOut, long jobPeak, long oomKills)
    {
        if (timedOut)
            return "killed: timed out";
        if (exitCode == 0)
            return "ok";
        var code = exitCode is >= 0 and <= 255
            ? exitCode.ToString(CultureInfo.InvariantCulture)
            : "0x" + exitCode.ToString("X8", CultureInfo.InvariantCulture);
        if (oomKills > 0)
            return "killed: cgroup OOM killer (memory.events oom_kill " + oomKills.ToString(CultureInfo.InvariantCulture) + ", exit code " + code + ")";
        if (exitCode == 137)
            return "killed: SIGKILL, the OOM killer under the cap (exit code 137)";
        if (exitCode == ChildExitCodes.OutOfMemory)
            return "failed: OutOfMemoryException (exit code " + code + ")";
        if (_job is not null && jobPeak >= 0 && jobPeak >= _job.CommitLimit * 9 / 10)
            return "killed: commit limit (job peak commit " + ProcessMemory.Megabytes(jobPeak) + " MB, exit code " + code + ")";
        return "failed: exit code " + code;
    }
}

/// <summary>What a capped child printed and how it ended.</summary>
internal sealed record ChildOutcome(List<string> Lines, int ExitCode, bool TimedOut, long JobPeakCommit, string Result)
{
    internal bool Succeeded => ExitCode == 0 && !TimedOut;

    internal string? Stats => Lines.LastOrDefault(static line => line.StartsWith("STATS ", StringComparison.Ordinal));
}

/// <summary>The exit codes a child sets itself.</summary>
internal static class ChildExitCodes
{
    /// <summary>The child caught an <see cref="OutOfMemoryException"/> (a commit the cap refused).</summary>
    internal const int OutOfMemory = 3;

    /// <summary>Whether a task's failure is an <see cref="OutOfMemoryException"/> (a pipeline thread's commit the cap refused).</summary>
    internal static bool IsOutOfMemory(AggregateException exception)
        => exception.Flatten().InnerExceptions.Any(static inner => inner is OutOfMemoryException);
}
