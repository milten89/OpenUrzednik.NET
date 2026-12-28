using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public async Task Release_OneOfTwoConsumers_KeepsTheBlockUntilTheOtherReleases()
    {
        // Arrange: a pool of 1, published to two consumers.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 2, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        var first = pipeline.Take(0).ShouldNotBeNull();
        var second = pipeline.Take(1).ShouldNotBeNull();
        var rent = Task.Run(pipeline.Rent, TestContext.Current.CancellationToken);

        // Act
        pipeline.Release(first);
        var waitingAfterOne = await StaysIncompleteAsync(rent);
        pipeline.Release(second);

        // Assert
        second.ShouldBeSameAs(first);
        waitingAfterOne.ShouldBeTrue();
        (await rent).ShouldBeSameAs(first);
    }

    [Fact]
    public void Release_EveryConsumer_ReturnsTheBlockToThePool()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        var chunk = pipeline.Take(0).ShouldNotBeNull();

        // Act
        pipeline.Release(chunk);

        // Assert
        pipeline.Rent().ShouldBeSameAs(chunk);
    }
}
