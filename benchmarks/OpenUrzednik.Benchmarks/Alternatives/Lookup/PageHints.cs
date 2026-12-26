using System.Runtime.InteropServices;

namespace OpenUrzednik.Benchmarks.Alternatives.Lookup;

/// <summary>What a mapped day file is told, or done, when the store opens it (#464, step 10; #461).</summary>
public enum MappedWarmUp
{
    /// <summary>Nothing: the operating system's defaults (read-ahead and fault-around on a page fault).</summary>
    None,

    /// <summary>
    /// #461's hint: random access for the whole mapping (Linux <c>madvise(MADV_RANDOM)</c>; Windows has no such hint for a mapped
    /// view), and the two prefix indexes and the masks touched once, so a cold lookup faults in only its bucket.
    /// </summary>
    RandomHint,

    /// <summary>The whole file read in up front (Windows <c>PrefetchVirtualMemory</c>, Linux <c>madvise(MADV_WILLNEED)</c>, then every page touched).</summary>
    PrefetchAll,
}

/// <summary>The page-cache hints of #461 for a mapped range, by P/Invoke (.NET has no managed API for them).</summary>
internal static unsafe class PageHints
{
    private const int PageSize = 4096;
    private const int MadviseRandom = 1;
    private const int MadviseWillNeed = 3;

    /// <summary>Linux <c>madvise(MADV_RANDOM)</c>; false where there's no such hint (Windows, macOS untested).</summary>
    internal static bool Random(byte* address, long length)
        // codeql[cs/call-to-unmanaged-code] #461's page-cache hint: .NET has no managed API for madvise or PrefetchVirtualMemory, and the benchmark measures this call.
        => RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Madvise(address, (nuint)length, MadviseRandom) == 0;

    /// <summary>Asks the operating system to read the range in, and returns whether it took the request.</summary>
    internal static bool Prefetch(byte* address, long length)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var range = new MemoryRange { Address = address, Length = (nuint)length };
            // codeql[cs/call-to-unmanaged-code] #461's page-cache hint: .NET has no managed API for madvise or PrefetchVirtualMemory, and the benchmark measures this call.
            return PrefetchVirtualMemory(new IntPtr(-1), 1, &range, 0);
        }

        // codeql[cs/call-to-unmanaged-code] #461's page-cache hint: .NET has no managed API for madvise or PrefetchVirtualMemory, and the benchmark measures this call.
        return RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Madvise(address, (nuint)length, MadviseWillNeed) == 0;
    }

    /// <summary>Reads one byte of every page of the range, so each page is in memory; returns their sum, so the reads stay.</summary>
    internal static long Touch(byte* address, long length)
    {
        long sum = 0;
        for (long offset = 0; offset < length; offset += PageSize)
            sum += address[offset];
        return sum;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("libc", EntryPoint = "madvise", SetLastError = true)]
    // codeql[cs/unmanaged-code] The declaration of a page-cache hint .NET has no managed API for (#461).
    private static extern int Madvise(byte* address, nuint length, int advice);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    // codeql[cs/unmanaged-code] The declaration of a page-cache hint .NET has no managed API for (#461).
    private static extern bool PrefetchVirtualMemory(IntPtr process, nuint count, MemoryRange* ranges, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryRange
    {
        public byte* Address;
        public nuint Length;
    }
}
