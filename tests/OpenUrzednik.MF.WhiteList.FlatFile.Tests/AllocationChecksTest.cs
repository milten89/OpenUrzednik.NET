// .NET Framework has no GC.GetAllocatedBytesForCurrentThread: the zero-allocation tests are .NET only.
#if NET
using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

// The planted examples of the zero-allocation tests (#564): the measurement sees an allocation, and ignores the first call's.
public sealed class AllocationChecksTest
{
    [Fact]
    public void Measure_ActionThatAllocates_ReportsTheBytes()
    {
        // Arrange
        AllocationChecks.SkipUnderStryker();
        object? sink = null;

        // Act
        var allocated = AllocationChecks.Measure(() => sink = new byte[1000]);

        // Assert
        allocated.ShouldBeGreaterThanOrEqualTo(1000);
        sink.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesOnlyTheFirstTime_ReportsNothing()
    {
        // Arrange
        AllocationChecks.SkipUnderStryker();
        object? cache = null;

        // Act
        var allocated = AllocationChecks.Measure(() => cache ??= new byte[1000]);

        // Assert
        allocated.ShouldBe(0);
        cache.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesNothing_ReportsNothing()
    {
        // Arrange
        AllocationChecks.SkipUnderStryker();
        var sum = 0;

        // Act
        var allocated = AllocationChecks.Measure(() => sum++);

        // Assert
        allocated.ShouldBe(0);
        sum.ShouldBe(2);
    }
}
#endif
