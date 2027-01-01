// .NET Framework has no GC.GetAllocatedBytesForCurrentThread: the zero-allocation tests are .NET only.
#if NET
namespace OpenUrzednik.TestCommon;

/// <summary>
/// The zero-allocation tests (#564, #572; performance.md): the fewest bytes the calling thread allocates in one of several calls, the
/// only place a test reads <see cref="GC.GetAllocatedBytesForCurrentThread"/> (<c>TestConventionsTest</c>). Stryker.NET's instrumentation
/// allocates, and a mutation shard reruns each test for each mutant, so these tests skip under it
/// (<c>Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker)</c>): the plain run checks the allocation.
/// </summary>
public static class ThreadAllocations
{
    /// <summary>The calls <see cref="Measure"/> makes, each measured on its own.</summary>
    public const int Calls = 10;

    /// <summary>The reason a zero-allocation test is skipped under Stryker.NET.</summary>
    public const string SkippedUnderStryker =
        "Under Stryker.NET: the instrumented code allocates, and the plain test run checks the allocation (#564).";

    // Set by Stryker.NET's test runner for the run of each mutant.
    private const string StrykerMutantFileVariable = "STRYKER_MUTANT_FILE";

    /// <summary>Gets a value indicating whether Stryker.NET runs the tests.</summary>
    public static bool UnderStryker => Environment.GetEnvironmentVariable(StrykerMutantFileVariable) is not null;

    /// <summary>
    /// The fewest bytes the calling thread allocates in one of <see cref="Calls"/> calls of <paramref name="action"/>, each measured on
    /// its own.
    /// </summary>
    /// <remarks>
    /// The first call creates what the path creates once (a thread's hash, a type's static state, the JIT's own allocations), and a
    /// later call can read bytes the thread never allocated. In .NET 10 (v10.0.16, <c>src/runtime/src/coreclr/gc/gc.cpp</c> of
    /// dotnet/dotnet@70751fcf), a background GC that ends its mark phase voids every thread's allocation context without taking the
    /// unused part off the thread's count (<c>void_allocation</c>), so <see cref="GC.GetAllocatedBytesForCurrentThread"/> grows by up
    /// to one allocation context (about 8 KB) during whichever call is running. dotnet/runtime's main branch takes the unused bytes off
    /// (<c>retire_allocation_context</c> in <c>src/coreclr/gc/allocation.cpp</c>); dotnet/runtime#134724, which reports the growth
    /// around a <c>Thread.SpinWait</c>, is still open and names no fix. A single measured call after a warm-up call read 4,824 bytes
    /// once on CI where the path allocates nothing (#572). The fewest can't hide an allocation of every call: each call's reading holds
    /// it, so the fewest does too. It hides only an allocation some call skips, which a single measured call missed as well whenever
    /// that call was one of those that skip it.
    /// </remarks>
    /// <param name="action">The call to measure.</param>
    /// <returns>The fewest bytes of one call.</returns>
    public static long Measure(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var fewest = long.MaxValue;
        for (var call = 0; call < Calls; call++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return fewest;
    }

    /// <summary>
    /// The fewest bytes the calling thread allocates between two points of one of <see cref="Calls"/> calls of
    /// <paramref name="action"/>, each measured on its own as <see cref="Measure"/> does: a part of a path whose other allocations
    /// aren't the test's subject.
    /// </summary>
    /// <param name="action">The call to measure. It calls its argument twice on the calling thread: where the part starts and where it
    /// ends.</param>
    /// <returns>The fewest bytes of one call's part.</returns>
    /// <exception cref="InvalidOperationException">A call of <paramref name="action"/> didn't mark exactly two points.</exception>
    public static long MeasureBetween(Action<Action> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var fewest = long.MaxValue;
        var marks = 0;
        var start = 0L;
        var end = 0L;
        Action mark = () =>
        {
            start = end;
            end = GC.GetAllocatedBytesForCurrentThread();
            marks++;
        };
        for (var call = 0; call < Calls; call++)
        {
            marks = 0;
            action(mark);
            if (marks != 2)
                throw new InvalidOperationException("The call must mark two points: the start and the end of the part to measure.");
            fewest = Math.Min(fewest, end - start);
        }

        return fewest;
    }
}
#endif
