using System.Reflection;

using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

#if NET
using System.Runtime.Intrinsics;
#endif

namespace OpenUrzednik.Benchmarks.Alternatives;

/// <summary>The runtimes and hardware an alternative needs (#464).</summary>
[Flags]
public enum Runs
{
    /// <summary>.NET Framework (the netstandard2.0 build of the library).</summary>
    NetFramework = 1,

    /// <summary>.NET 8 and .NET 9.</summary>
    Net8 = 2,

    /// <summary>.NET 10 and later (.NET 11 runs the net10.0 build).</summary>
    Net10 = 4,

    /// <summary>Every .NET (Core) runtime.</summary>
    Net = Net8 | Net10,

    /// <summary>Every runtime.</summary>
    All = NetFramework | Net,

    /// <summary>Needs 256-bit vectors in hardware (AVX2 on x64); checked in the host process.</summary>
    Vector256 = 8,

    /// <summary>Needs 512-bit vectors in hardware (AVX-512 on x64); checked in the host process.</summary>
    Vector512 = 16,
}

/// <summary>
/// Marks a benchmark method of an alternative that exists only on some runtimes or needs some hardware. Every method compiles on every
/// target (BenchmarkDotNet's generated project for each runtime calls the methods the host found), and one that can't run throws
/// <see cref="NotSupportedException"/>; <see cref="Columns.FlatFileConfig"/> filters such a case out instead of failing it.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RunsOnAttribute(Runs runs) : Attribute
{
    public Runs Runs { get; } = runs;

    /// <summary>Whether the case's runtime (the job's, else the host's) and the host's hardware fit the method's attribute.</summary>
    internal static bool IsRunnable(BenchmarkCase benchmarkCase)
    {
        var attribute = benchmarkCase.Descriptor.WorkloadMethod.GetCustomAttribute<RunsOnAttribute>();
        if (attribute is null)
            return true;

        var runs = attribute.Runs;
        if ((runs & RuntimeOf(benchmarkCase)) == 0)
            return false;
#if NET
        if ((runs & Runs.Vector256) != 0 && !Vector256.IsHardwareAccelerated)
            return false;
        if ((runs & Runs.Vector512) != 0 && !Vector512.IsHardwareAccelerated)
            return false;
#endif
        return true;
    }

    /// <summary>The runtime of this process, as <see cref="Runs"/>.</summary>
    internal static Runs Current
    {
        get
        {
#if NET10_0_OR_GREATER
            return Runs.Net10;
#elif NET
            return Runs.Net8;
#else
            return Runs.NetFramework;
#endif
        }
    }

    /// <summary>Whether this process can run a method marked <paramref name="runs"/>.</summary>
    internal static bool CanRunHere(Runs runs)
    {
        if ((runs & Current) == 0)
            return false;
#if NET
        if ((runs & Runs.Vector256) != 0 && !Vector256.IsHardwareAccelerated)
            return false;
        if ((runs & Runs.Vector512) != 0 && !Vector512.IsHardwareAccelerated)
            return false;
#endif
        return true;
    }

    private static Runs RuntimeOf(BenchmarkCase benchmarkCase)
    {
        var runtime = benchmarkCase.Job.Environment.Runtime;
        if (runtime is null)
            return Current;
        if (runtime is ClrRuntime)
            return Runs.NetFramework;
        // The job added for .NET 11 carries RuntimeMoniker.Net10_0 (Infrastructure/BenchmarkRunner.cs).
        return runtime.RuntimeMoniker is RuntimeMoniker.Net80 or RuntimeMoniker.Net90 ? Runs.Net8 : Runs.Net10;
    }
}
