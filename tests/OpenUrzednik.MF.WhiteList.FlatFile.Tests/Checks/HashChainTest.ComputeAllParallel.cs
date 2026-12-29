using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
#if NET
using OpenUrzednik.TestCommon;
#endif

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

// The Speed profile's mask candidates over the cores (#479): the same hashes as on one thread, whatever the split.
public sealed partial class HashChainTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int ParallelFixedCases = 40;
    private const ulong ParallelFixedSeed = 479;

    [Theory]
    [InlineData(23, 24, 4)]
    [InlineData(23, 24, 1)]
    [InlineData(23, 2, 4)]
    [InlineData(23, 5, 8)]
    [InlineData(5, 8, 4)]
    [InlineData(2, 2, 1)]
    public void ComputeAllParallel_SeveralThreads_ComputesEachInOrder(int count, int parallelism, int minChunk)
    {
        // Arrange: the busiest bank's 23 candidates over 24 threads in runs of a Vector256 pass or of one chain, over fewer threads
        // than runs, in runs of a Vector512 pass, a few chains over two runs, and one chain per thread.
        var messages = PairMessages(count);
        var hashes = new WhiteListFlatFileHash[count];

        // Act
        HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, 2, hashes, parallelism, minChunk, TestContext.Current.CancellationToken);

        // Assert
        hashes.Select(Bytes).ShouldBe(Enumerable.Range(0, count)
            .Select(i => StoreDays.ReferenceChain(messages.AsSpan(i * ChainInput.PairMessageLength, ChainInput.PairMessageLength).ToArray(), 2)));
    }

    [Fact]
    public void ComputeAllParallel_PackageChunk_ComputesWhatOneThreadComputes()
    {
        // Arrange: what the verifier passes with the Speed profile on this machine.
        var messages = PairMessages(23);
        var expected = new WhiteListFlatFileHash[23];
        HashChain.ComputeAll(messages, ChainInput.PairMessageLength, 3, expected);
        var hashes = new WhiteListFlatFileHash[23];

        // Act
        HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, 3, hashes, Environment.ProcessorCount, TestContext.Current.CancellationToken);

        // Assert
        hashes.ShouldBe(expected);
    }

    [Theory]
    [InlineData(3, 1, 1)]
    [InlineData(4, 8, 4)]
    public void ComputeAllParallel_OneThreadAndCancelledToken_ComputesOnTheCallingThread(int count, int parallelism, int minChunk)
    {
        // Arrange: one thread, or too few chains for a second run: the calling thread computes them, as the other profiles do, without
        // a point to stop at.
        var messages = PairMessages(count);
        var hashes = new WhiteListFlatFileHash[count];
        var expected = new WhiteListFlatFileHash[count];
        HashChain.ComputeAll(messages, ChainInput.PairMessageLength, 2, expected);

        // Act
        HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, 2, hashes, parallelism, minChunk, new CancellationToken(true));

        // Assert
        hashes.ShouldBe(expected);
    }

    [Theory]
    [InlineData(2, 2, 1)]
    [InlineData(23, 24, 4)]
    public void ComputeAllParallel_TwoThreadsOrMoreAndCancelledToken_ThrowsOperationCanceledExceptionBeforeAnyChain(int count, int parallelism, int minChunk)
    {
        // Arrange
        var messages = PairMessages(count);
        var hashes = new WhiteListFlatFileHash[count];

        // Act
        Should.Throw<OperationCanceledException>(
            () => HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, 2, hashes, parallelism, minChunk, new CancellationToken(true)));

        // Assert: Parallel.For checks the token before it starts a run.
        hashes.ShouldAllBe(hash => hash == default);
    }

    [Fact]
    public void ComputeAllParallel_NoMessages_WritesNothing()
    {
        // Act & Assert
        Should.NotThrow(() => HashChain.ComputeAllParallel([], ChainInput.PairMessageLength, 2, [], 8, 1, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ComputeAllParallel_RandomSplits_ComputesWhatOneThreadComputes()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(ParallelFixedCases, ParallelFixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte Count, byte Parallelism, byte MinChunk, byte Rounds)>();
        var property = Prop.ForAll(inputs, input => CheckRandomSplit(input.Count % 33, 1 + (input.Parallelism % 32), 1 << (input.MinChunk % 4), 1 + (input.Rounds % 2)));

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }

    // `count` chains over at most `parallelism` threads in runs of at least `minChunk` (1, 2, 4 or 8) against the same chains on one
    // thread.
    private static void CheckRandomSplit(int count, int parallelism, int minChunk, int rounds)
    {
        var messages = PairMessages(count);
        var expected = new WhiteListFlatFileHash[count];
        HashChain.ComputeAll(messages, ChainInput.PairMessageLength, rounds, expected);
        var hashes = new WhiteListFlatFileHash[count];

        HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, rounds, hashes, parallelism, minChunk, CancellationToken.None);

        hashes.ShouldBe(expected);
    }

#if NET
    // The verifier's serial check (one thread, the Balanced and Memory profiles' path, and the Speed profile's when there is one core): it
    // allocates nothing per check (performance.md; ComputeAllParallel's comment on the closure of the threaded path).
    [Theory]
    [InlineData(1)]
    [InlineData(23)]
    public void ComputeAllParallel_OneThread_AllocatesNothing(int count)
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var messages = PairMessages(count);
        var hashes = new WhiteListFlatFileHash[count];

        // Act
        var allocated = ThreadAllocations.Measure(() => HashChain.ComputeAllParallel(messages, ChainInput.PairMessageLength, 3, hashes, 1, default));

        // Assert
        allocated.ShouldBe(0, "the serial check allocates nothing per call: no closure, no array, no boxing (performance.md)");
    }
#endif
}
