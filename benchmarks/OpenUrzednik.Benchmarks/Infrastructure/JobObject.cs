using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.Benchmarks.Infrastructure;

/// <summary>
/// A Windows Job Object that caps one child process (#464's memory cap): the process's commit (<c>JOB_OBJECT_LIMIT_PROCESS_MEMORY</c>;
/// a commit past it fails) and its working set (<c>JOB_OBJECT_LIMIT_WORKINGSET</c>, the mapped file pages the commit doesn't count),
/// and the child dies with the job's handle (<c>JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE</c>). When the job refuses the working-set limit,
/// the child gets a hard maximum of its own instead (<c>SetProcessWorkingSetSizeEx</c> with <c>QUOTA_LIMITS_HARDWS_MAX_ENABLE</c>).
/// Microsoft Learn: JOBOBJECT_BASIC_LIMIT_INFORMATION, JOBOBJECT_EXTENDED_LIMIT_INFORMATION, SetInformationJobObject,
/// AssignProcessToJobObject, SetProcessWorkingSetSizeEx.
/// </summary>
internal sealed class JobObject : IDisposable
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint LimitWorkingSet = 0x00000001;
    private const uint LimitProcessMemory = 0x00000100;
    private const uint LimitKillOnJobClose = 0x00002000;
    private const uint HardWorkingSetMinDisable = 0x00000002;
    private const uint HardWorkingSetMaxEnable = 0x00000004;

    // MinimumWorkingSetSize can't be 0 next to a maximum; 1 MiB is above the 20-page floor.
    private const long MinimumWorkingSet = 1024 * 1024;

    private IntPtr _handle;
    private bool _workingSetInJob;

    private JobObject(IntPtr handle, long commitLimit)
    {
        _handle = handle;
        CommitLimit = commitLimit;
    }

    internal long CommitLimit { get; }

    /// <summary>A job with a commit limit and a working-set maximum of <paramref name="bytes"/> each, if the job takes the latter.</summary>
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The guard owns the new job until Release hands it to the caller.")]
    internal static JobObject Create(long bytes, out string mechanism)
    {
        // codeql[cs/call-to-unmanaged-code] The Windows Job Object API that caps the child's memory (#464) has no managed equivalent.
        var handle = CreateJobObjectW(IntPtr.Zero, null);
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException("CreateJobObject failed: error " + Describe(Marshal.GetLastWin32Error()));
        // The guard closes the job unless it is returned.
        using var guard = new DisposeGuard<JobObject>(new JobObject(handle, bytes));
        var job = guard.Value;
        var megabytes = (bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MiB";
        var info = Limits(bytes, LimitProcessMemory | LimitKillOnJobClose | LimitWorkingSet);
        // codeql[cs/call-to-unmanaged-code] The Windows Job Object API that caps the child's memory (#464) has no managed equivalent.
        if (SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<ExtendedLimitInformation>()))
        {
            job._workingSetInJob = true;
            mechanism = "Job Object: commit ≤ " + megabytes + " (JOB_OBJECT_LIMIT_PROCESS_MEMORY), working set ≤ " + megabytes + " (JOB_OBJECT_LIMIT_WORKINGSET)";
            guard.Release();
            return job;
        }

        var refused = Marshal.GetLastWin32Error();
        info = Limits(bytes, LimitProcessMemory | LimitKillOnJobClose);
        // codeql[cs/call-to-unmanaged-code] The Windows Job Object API that caps the child's memory (#464) has no managed equivalent.
        if (!SetInformationJobObject(handle, JobObjectExtendedLimitInformation, ref info, (uint)Marshal.SizeOf<ExtendedLimitInformation>()))
        {
            var error = Marshal.GetLastWin32Error();
            throw new InvalidOperationException("SetInformationJobObject failed: error " + Describe(error));
        }

        mechanism = "Job Object: commit ≤ " + megabytes + " (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error "
            + Describe(refused) + ")";
        guard.Release();
        return job;
    }

    /// <summary>
    /// Puts <paramref name="process"/> into the job, and when the job has no working-set limit gives the process a hard maximum of its
    /// own (the parent holds a handle with <c>PROCESS_SET_QUOTA</c>; no privilege needed to lower a maximum).
    /// </summary>
    internal void Assign(Process process, long bytes, ref string mechanism)
    {
        // codeql[cs/call-to-unmanaged-code] The Windows Job Object API that caps the child's memory (#464) has no managed equivalent.
        if (!AssignProcessToJobObject(_handle, process.Handle))
            throw new InvalidOperationException("AssignProcessToJobObject failed: error " + Describe(Marshal.GetLastWin32Error()));
        if (_workingSetInJob)
            return;

        // codeql[cs/call-to-unmanaged-code] The per-process fallback when the job refuses the working-set limit: the hard working-set maximum (QUOTA_LIMITS_HARDWS_MAX_ENABLE) has no managed API.
        if (SetProcessWorkingSetSizeEx(process.Handle, (nuint)MinimumWorkingSet, (nuint)bytes, HardWorkingSetMinDisable | HardWorkingSetMaxEnable))
        {
            mechanism += ", working set ≤ " + (bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)";
            return;
        }

        var error = Marshal.GetLastWin32Error();
        mechanism += ", NO working-set cap (SetProcessWorkingSetSizeEx failed, error "
            + Describe(error) + ")";
    }

    // The code and its winerror.h name, never the OS text: Win32Exception.Message follows the OS language, and the output is committed.
    private static string Describe(int error) => error.ToString(CultureInfo.InvariantCulture) + error switch
    {
        5 => ", ERROR_ACCESS_DENIED",
        87 => ", ERROR_INVALID_PARAMETER",
        1314 => ", ERROR_PRIVILEGE_NOT_HELD",
        _ => "",
    };

    /// <summary>The peak commit of any process ever in the job (<c>PeakProcessMemoryUsed</c>), or -1.</summary>
    internal long PeakProcessCommit()
        // codeql[cs/call-to-unmanaged-code] The Windows Job Object API that caps the child's memory (#464) has no managed equivalent.
        => QueryInformationJobObject(_handle, JobObjectExtendedLimitInformation, out var info, (uint)Marshal.SizeOf<ExtendedLimitInformation>(), IntPtr.Zero)
            ? (long)info.PeakProcessMemoryUsed
            : -1;

    public void Dispose()
    {
        if (_handle == IntPtr.Zero)
            return;
        // codeql[cs/call-to-unmanaged-code] The job's handle is a raw handle from CreateJobObjectW, and CloseHandle is the only way to release it.
        CloseHandle(_handle);
        _handle = IntPtr.Zero;
    }

    private static ExtendedLimitInformation Limits(long bytes, uint flags)
    {
        var info = new ExtendedLimitInformation { ProcessMemoryLimit = (nuint)bytes };
        info.BasicLimitInformation.LimitFlags = flags;
        if ((flags & LimitWorkingSet) != 0)
        {
            info.BasicLimitInformation.MinimumWorkingSetSize = (nuint)MinimumWorkingSet;
            info.BasicLimitInformation.MaximumWorkingSetSize = (nuint)bytes;
        }

        return info;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    // codeql[cs/unmanaged-code] A kernel32 declaration of the Job Object API (no managed equivalent), loaded from System32 only.
    private static extern IntPtr CreateJobObjectW(IntPtr jobAttributes, string? name);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] A kernel32 declaration of the Job Object API (no managed equivalent), loaded from System32 only.
    private static extern bool SetInformationJobObject(IntPtr job, int informationClass, ref ExtendedLimitInformation information, uint length);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] A kernel32 declaration of the Job Object API (no managed equivalent), loaded from System32 only.
    private static extern bool QueryInformationJobObject(IntPtr job, int informationClass, out ExtendedLimitInformation information, uint length, IntPtr returnLength);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] A kernel32 declaration of the Job Object API (no managed equivalent), loaded from System32 only.
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] A kernel32 declaration of the per-process fallback: the hard working-set maximum (QUOTA_LIMITS_HARDWS_MAX_ENABLE) has no managed API; loaded from System32 only.
    private static extern bool SetProcessWorkingSetSizeEx(IntPtr process, nuint minimum, nuint maximum, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] The kernel32 call that releases the raw job handle from CreateJobObjectW; loaded from System32 only.
    private static extern bool CloseHandle(IntPtr handle);

    // JOBOBJECT_BASIC_LIMIT_INFORMATION (winnt.h); sequential layout pads it as C does.
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    // IO_COUNTERS: six ULONGLONGs.
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION.
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimitInformation
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }
}
