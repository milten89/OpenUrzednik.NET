using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void Publish_ShorterThanTheBlock_HandsOnTheLengthToEveryConsumer()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, consumers: 2, TestContext.Current.CancellationToken);

        // Act
        Publish(pipeline, 9, length: 2);

        // Assert
        var first = pipeline.Take(0).ShouldNotBeNull();
        var second = pipeline.Take(1).ShouldNotBeNull();
        first.Length.ShouldBe(2);
        second.ShouldBeSameAs(first);
    }

    [Fact]
    public void Publish_Stopped_Throws()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, consumers: 1, TestContext.Current.CancellationToken);
        var chunk = pipeline.Rent();
        pipeline.Stop();

        // Act & Assert
        Should.Throw<OperationCanceledException>(() => pipeline.Publish(chunk, BlockLength));
    }
}
