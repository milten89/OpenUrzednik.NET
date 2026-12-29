using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void Release_TakenBlock_ReturnsItToThePool()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        var chunk = pipeline.Take().ShouldNotBeNull();

        // Act
        pipeline.Release(chunk);

        // Assert
        pipeline.Rent().ShouldBeSameAs(chunk);
    }
}
