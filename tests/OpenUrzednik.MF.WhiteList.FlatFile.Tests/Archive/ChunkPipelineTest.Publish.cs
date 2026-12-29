using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void Publish_ShorterThanTheBlock_HandsOnTheLength()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);

        // Act
        Publish(pipeline, 9, length: 2);

        // Assert
        var chunk = pipeline.Take().ShouldNotBeNull();
        chunk.Length.ShouldBe(2);
        chunk.Buffer[0].ShouldBe((byte)9);
    }

    [Fact]
    public void Publish_Stopped_Throws()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);
        var chunk = pipeline.Rent();
        pipeline.Stop();

        // Act & Assert
        Should.Throw<OperationCanceledException>(() => pipeline.Publish(chunk, BlockLength));
    }
}
