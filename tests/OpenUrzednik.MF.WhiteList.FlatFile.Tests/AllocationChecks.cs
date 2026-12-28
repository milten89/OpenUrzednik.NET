// .NET Framework has no GC.GetAllocatedBytesForCurrentThread: the zero-allocation tests are .NET only, as HashChainTest.Compute's.
#if NET
namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The zero-allocation tests of the per-check paths (#564; performance.md): the bytes the calling thread allocates for one call
/// after a warm-up call. Stryker.NET's instrumentation allocates, and a mutation shard reruns each test for each mutant, so these tests
/// stay out of it (<see cref="SkipUnderStryker"/>): the plain run checks the allocation.
/// </summary>
internal static class AllocationChecks
{
    /// <summary>The reason a zero-allocation test is skipped under Stryker.NET.</summary>
    internal const string SkippedUnderStryker =
        "Under Stryker.NET: the instrumented code allocates, and the plain test run checks the allocation (#564).";

    /// <summary>Skips the calling test under Stryker.NET.</summary>
    internal static void SkipUnderStryker() => Assert.SkipWhen(PropertyChecks.UnderStryker, SkippedUnderStryker);

    /// <summary>
    /// The bytes the calling thread allocates for one call of <paramref name="action"/>, after a first call that creates what the path
    /// creates once (a thread's hash, a type's static state, the JIT's own allocations).
    /// </summary>
    internal static long Measure(Action action)
    {
        action();
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
#endif
