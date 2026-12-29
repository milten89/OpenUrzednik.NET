// .NET Framework has no GC.GetAllocatedBytesForCurrentThread: the zero-allocation tests are .NET only.
#if NET
namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The zero-allocation tests of the per-check paths (#564; performance.md): the fewest bytes the calling thread allocates in one of
/// several calls. Stryker.NET's instrumentation allocates, and a mutation shard reruns each test for each mutant, so these tests stay out
/// of it (<see cref="SkipUnderStryker"/>): the plain run checks the allocation.
/// </summary>
internal static class AllocationChecks
{
    /// <summary>The calls <see cref="Measure"/> makes, each measured on its own.</summary>
    internal const int Calls = 10;

    /// <summary>The reason a zero-allocation test is skipped under Stryker.NET.</summary>
    internal const string SkippedUnderStryker =
        "Under Stryker.NET: the instrumented code allocates, and the plain test run checks the allocation (#564).";

    /// <summary>Skips the calling test under Stryker.NET.</summary>
    internal static void SkipUnderStryker() => Assert.SkipWhen(PropertyChecks.UnderStryker, SkippedUnderStryker);

    /// <summary>
    /// The fewest bytes the calling thread allocates in one of <see cref="Calls"/> calls of <paramref name="action"/>, each measured on
    /// its own.
    /// </summary>
    /// <remarks>
    /// The first call creates what the path creates once (a thread's hash, a type's static state, the JIT's own allocations), and any
    /// later call may meet a one-off of the runtime on the calling thread: a single warm-up call and one measured call read 4,824 bytes
    /// once on CI where the path allocates nothing (#572). The fewest can't hide an allocation of every call: each call's reading holds
    /// it, so the fewest does too. It hides only an allocation some call skips, which a single measured call missed as well whenever
    /// that call was one of those that skip it.
    /// </remarks>
    internal static long Measure(Action action)
    {
        var fewest = long.MaxValue;
        for (var call = 0; call < Calls; call++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return fewest;
    }
}
#endif
