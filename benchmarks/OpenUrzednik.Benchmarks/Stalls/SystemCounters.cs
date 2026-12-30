using System.Runtime.InteropServices;

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>The Windows performance counters <see cref="SystemCounters"/> reads (#548).</summary>
internal enum SystemCounter
{
    /// <summary>Microsoft Defender's engine (<c>MsMpEng</c>): CPU, in percent of one logical processor.</summary>
    DefenderCpu,

    /// <summary>Every physical disk: bytes written to the device per second.</summary>
    DiskWrite,

    /// <summary>Every physical disk: the average time of one write, in seconds.</summary>
    DiskWriteLatency,

    /// <summary>Every physical disk: the average number of requests queued.</summary>
    DiskQueue,

    /// <summary>The file cache's dirty pages: written by programs, not yet by the lazy writer (an instant value).</summary>
    DirtyPages,

    /// <summary>Every processor: busy time, in percent.</summary>
    CpuBusy,

    /// <summary>Every processor: the clock against its nominal one, in percent (lower: power or thermal throttling).</summary>
    CpuPerformance,
}

/// <summary>
/// A few Windows performance counters read through PDH, for the write-stall diagnosis (#548): Defender's engine, the disks, the
/// file cache and the processors. <see cref="Collect"/> takes a sample; a rate counter's <see cref="Value"/> is its average between
/// the last two samples, an instant counter's the last sample. English counter paths (<c>PdhAddEnglishCounterW</c>), so a Windows in
/// another language reads the same counters. A counter Windows doesn't have (no Defender, no permission) and every counter on another
/// OS read as <see cref="double.NaN"/>. Microsoft Learn: PdhOpenQueryW, PdhAddEnglishCounterW, PdhCollectQueryData,
/// PdhGetFormattedCounterValue, PdhCloseQuery.
/// </summary>
internal sealed class SystemCounters : IDisposable
{
    private const uint FormatDouble = 0x00000200;
    private const uint FormatNoCap100 = 0x00008000;

    private static readonly Dictionary<SystemCounter, string> Paths = new()
    {
        [SystemCounter.DefenderCpu] = @"\Process(MsMpEng)\% Processor Time",
        [SystemCounter.DiskWrite] = @"\PhysicalDisk(_Total)\Disk Write Bytes/sec",
        [SystemCounter.DiskWriteLatency] = @"\PhysicalDisk(_Total)\Avg. Disk sec/Write",
        [SystemCounter.DiskQueue] = @"\PhysicalDisk(_Total)\Avg. Disk Queue Length",
        [SystemCounter.DirtyPages] = @"\Cache\Dirty Pages",
        [SystemCounter.CpuBusy] = @"\Processor Information(_Total)\% Processor Time",
        [SystemCounter.CpuPerformance] = @"\Processor Information(_Total)\% Processor Performance",
    };

    private readonly Dictionary<SystemCounter, IntPtr> _counters = [];
    private IntPtr _query;

    private SystemCounters()
    {
    }

    /// <summary>The counters asked for that this machine doesn't have, by name (empty when all are there).</summary>
    internal IReadOnlyList<string> Missing { get; private set; } = [];

    /// <summary>Opens a query of <paramref name="counters"/> and takes its first sample.</summary>
    internal static SystemCounters Open(params SystemCounter[] counters)
    {
        var opened = new SystemCounters();
        var missing = new List<string>();
        // codeql[cs/call-to-unmanaged-code] The Windows performance counters (PDH) have no managed API on .NET; System.Diagnostics.PerformanceCounter is a package.
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || PdhOpenQueryW(null, IntPtr.Zero, out opened._query) != 0)
        {
            opened._query = IntPtr.Zero;
            opened.Missing = counters.Select(counter => counter.ToString()).ToList();
            return opened;
        }

        foreach (var counter in counters)
        {
            // codeql[cs/call-to-unmanaged-code] The Windows performance counters (PDH) have no managed API on .NET; System.Diagnostics.PerformanceCounter is a package.
            if (PdhAddEnglishCounterW(opened._query, Paths[counter], IntPtr.Zero, out var handle) == 0)
                opened._counters[counter] = handle;
            else
                missing.Add(counter.ToString());
        }

        opened.Missing = missing;
        opened.Collect();
        return opened;
    }

    /// <summary>Takes a sample of every counter.</summary>
    internal void Collect()
    {
        if (_query == IntPtr.Zero)
            return;
        // codeql[cs/call-to-unmanaged-code] The Windows performance counters (PDH) have no managed API on .NET; System.Diagnostics.PerformanceCounter is a package.
        _ = PdhCollectQueryData(_query);
    }

    /// <summary>The counter's value from the last samples, or <see cref="double.NaN"/>.</summary>
    internal double Value(SystemCounter counter)
    {
        if (!_counters.TryGetValue(counter, out var handle))
            return double.NaN;
        // codeql[cs/call-to-unmanaged-code] The Windows performance counters (PDH) have no managed API on .NET; System.Diagnostics.PerformanceCounter is a package.
        return PdhGetFormattedCounterValue(handle, FormatDouble | FormatNoCap100, IntPtr.Zero, out var value) == 0 && value.Status == 0
            ? value.Double
            : double.NaN;
    }

    public void Dispose()
    {
        if (_query == IntPtr.Zero)
            return;
        // codeql[cs/call-to-unmanaged-code] The query is a raw PDH handle from PdhOpenQueryW, and PdhCloseQuery is the only way to release it (with its counters).
        _ = PdhCloseQuery(_query);
        _query = IntPtr.Zero;
        _counters.Clear();
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    // codeql[cs/unmanaged-code] A pdh.dll declaration of the performance counter API (no managed equivalent on .NET), loaded from System32 only.
    private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    // codeql[cs/unmanaged-code] A pdh.dll declaration of the performance counter API (no managed equivalent on .NET), loaded from System32 only.
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")]
    // codeql[cs/unmanaged-code] A pdh.dll declaration of the performance counter API (no managed equivalent on .NET), loaded from System32 only.
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")]
    // codeql[cs/unmanaged-code] A pdh.dll declaration of the performance counter API (no managed equivalent on .NET), loaded from System32 only.
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FormattedValue value);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("pdh.dll")]
    // codeql[cs/unmanaged-code] A pdh.dll declaration of the performance counter API (no managed equivalent on .NET), loaded from System32 only.
    private static extern uint PdhCloseQuery(IntPtr query);

    // PDH_FMT_COUNTERVALUE (pdh.h): the status, then a union whose double sits at offset 8 (the union holds 8-byte members).
    [StructLayout(LayoutKind.Explicit)]
    private struct FormattedValue
    {
        [FieldOffset(0)]
        public uint Status;

        [FieldOffset(8)]
        public double Double;
    }
}
