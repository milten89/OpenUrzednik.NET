using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void Constructor_TokenCancelledAlready_StopsThePipeline()
    {
        // Arrange
        var cancelled = new CancellationToken(canceled: true);

        // Act: the cancellation's end runs in the constructor, after the queues exist.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, cancelled);

        // Assert: every call throws the cancellation, Take with the caller's token, and the end that follows changes nothing.
        pipeline.IsStopped.ShouldBeTrue();
        Should.Throw<OperationCanceledException>(pipeline.Rent);
        Should.Throw<OperationCanceledException>(() => pipeline.Publish(new ChunkPipeline.Chunk(BlockLength), BlockLength));
        Should.Throw<OperationCanceledException>(() => pipeline.Take()).CancellationToken.ShouldBe(cancelled);
        pipeline.Complete();
        Should.Throw<OperationCanceledException>(() => pipeline.Take()).CancellationToken.ShouldBe(cancelled);
    }
}
