// .NET Framework has no GC.GetAllocatedBytesForCurrentThread: the zero-allocation tests are .NET only.
#if NET
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

// The planted examples of the zero-allocation tests (#564, #572; the helper is TestCommon's): the measurement sees an allocation of every call, and ignores one a
// call skips, the first call's or a later one-off.
public sealed class ThreadAllocationsTest
{
    // The bytes of the planted one-off: the allocation CI measured once where the serial check allocates nothing (#572).
    private const int OneOffBytes = 4800;

    [Fact]
    public void Measure_ActionThatAllocates_ReportsTheBytes()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        object? sink = null;

        // Act
        var allocated = ThreadAllocations.Measure(() => sink = new byte[1000]);

        // Assert
        allocated.ShouldBeGreaterThanOrEqualTo(1000);
        sink.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesOnlyTheFirstTime_ReportsNothing()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        object? cache = null;

        // Act
        var allocated = ThreadAllocations.Measure(() => cache ??= new byte[1000]);

        // Assert
        allocated.ShouldBe(0);
        cache.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesOnceOnALaterCall_ReportsNothing()
    {
        // Arrange: the shape of the flake (#572): the path allocates nothing, and one call after the first meets a one-off.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var calls = 0;
        object? sink = null;

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            if (++calls == 2)
            {
                sink = new byte[OneOffBytes];
            }
        });

        // Assert
        allocated.ShouldBe(0);
        sink.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesOnAllCallsButOneLaterCall_ReportsNothing()
    {
        // Arrange: only the fewest reads 0 here; the first call's, the last call's, the median, the sum and the most all read the
        // allocation.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var calls = 0;
        object? sink = null;

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            if (++calls != 5)
            {
                sink = new byte[OneOffBytes];
            }
        });

        // Assert
        allocated.ShouldBe(0);
        calls.ShouldBe(ThreadAllocations.Calls);
        sink.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesOnEveryCallAndOnceMore_ReportsTheBytesOfEveryCall()
    {
        // Arrange: a one-off on top of an allocation of every call neither hides the allocation nor adds to it.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var calls = 0;
        object? sink = null;
        object? oneOff = null;

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            sink = new byte[100];
            if (++calls == 2)
            {
                oneOff = new byte[OneOffBytes];
            }
        });

        // Assert
        allocated.ShouldBeInRange(100, OneOffBytes - 1);
        sink.ShouldNotBeNull();
        oneOff.ShouldNotBeNull();
    }

    [Fact]
    public void Measure_ActionThatAllocatesNothing_ReportsNothing()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var calls = 0;

        // Act
        var allocated = ThreadAllocations.Measure(() => calls++);

        // Assert
        allocated.ShouldBe(0);
        calls.ShouldBe(ThreadAllocations.Calls);
    }

    [Fact]
    public void MeasureBetween_AllocationsAroundThePart_ReportsOnlyTheParts()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        object? sink = null;
        var expected = ThreadAllocations.Measure(() => sink = new byte[100]);

        // Act
        var allocated = ThreadAllocations.MeasureBetween(mark =>
        {
            sink = new byte[OneOffBytes];
            mark();
            sink = new byte[100];
            mark();
            sink = new byte[OneOffBytes];
        });

        // Assert
        allocated.ShouldBe(expected);
        expected.ShouldBeGreaterThanOrEqualTo(100);
        sink.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void MeasureBetween_NotTwoMarks_Throws(int marks)
    {
        // Act & Assert
        Should.Throw<InvalidOperationException>(() => ThreadAllocations.MeasureBetween(mark =>
        {
            for (var i = 0; i < marks; i++)
                mark();
        }));
    }
}
#endif
