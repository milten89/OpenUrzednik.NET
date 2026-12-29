using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void Rent_Always_GivesBlocksOfTheBlockLength()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);

        // Act
        var first = pipeline.Rent();
        var second = pipeline.Rent();

        // Assert
        first.Buffer.Length.ShouldBe(BlockLength);
        second.Buffer.Length.ShouldBe(BlockLength);
        second.ShouldNotBeSameAs(first);
    }

    [Fact]
    public async Task Rent_EveryBlockInFlight_WaitsForARelease()
    {
        // Arrange: a pool of 2; both blocks are published and not taken, so a producer that reads on would hold a third.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        Publish(pipeline, 2);
        var rent = Task.Run(pipeline.Rent, TestContext.Current.CancellationToken);

        // Act
        var waiting = await StaysIncompleteAsync(rent);
        var taken = pipeline.Take().ShouldNotBeNull();
        pipeline.Release(taken);

        // Assert: the released block is the one the producer gets.
        waiting.ShouldBeTrue();
        (await rent).ShouldBeSameAs(taken);
    }

    [Fact]
    public async Task Rent_ConsumerStalled_CapsThePublishedBlocksAtTheDepth()
    {
        // Arrange: nothing takes a block, and a producer publishes until it is stopped; it signals before its fourth block.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var published = 0;
        var fourth = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var producer = Task.Run(() =>
        {
            for (var block = 1; ; block++)
            {
                if (block == 4)
                    fourth.SetResult(true);
                Publish(pipeline, 1);
                Interlocked.Increment(ref published);
            }
        }, TestContext.Current.CancellationToken);

        // Act: once it reaches the fourth block, it must stay blocked there.
        await fourth.Task;
        var stalled = await StaysIncompleteAsync(producer);
        pipeline.Stop();

        // Assert
        stalled.ShouldBeTrue();
        await Should.ThrowAsync<OperationCanceledException>(() => producer);
        Volatile.Read(ref published).ShouldBe(3);
    }

    [Fact]
    public async Task Rent_Stopped_ThrowsOperationCanceledException()
    {
        // Arrange: the pool is empty, so Rent waits.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        var rent = Task.Run(pipeline.Rent, TestContext.Current.CancellationToken);
        (await StaysIncompleteAsync(rent)).ShouldBeTrue();

        // Act
        pipeline.Stop();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => rent);
    }

    [Fact]
    public void Rent_StoppedWithFreeBlocks_Throws()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);
        pipeline.Stop();

        // Act & Assert: a producer that is stopped doesn't read on while the pool has blocks.
        Should.Throw<OperationCanceledException>(pipeline.Rent);
    }
}
