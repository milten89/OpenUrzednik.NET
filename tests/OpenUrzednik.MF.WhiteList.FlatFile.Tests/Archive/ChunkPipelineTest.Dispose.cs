using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test is what a disposed pipeline does.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test calls Dispose itself: it is the call under test.")]
    public void Dispose_Always_ReleasesThePoolAndTheQueues()
    {
        // Arrange
        var pipeline = new ChunkPipeline(BlockLength, depth: 2, consumers: 1, TestContext.Current.CancellationToken);

        // Act
        pipeline.Dispose();

        // Assert
        Should.Throw<ObjectDisposedException>(pipeline.Rent);
        Should.Throw<ObjectDisposedException>(() => pipeline.Take(0));
        Should.Throw<ObjectDisposedException>(pipeline.Stop);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The task awaited in the block is the one the block's pipeline is disposed after: its end is what the test shows.")]
    public async Task Dispose_AfterStopWhileTheProducerWaited_ReturnsOnceThatCallEnded()
    {
        // Arrange: a producer blocked in Rent.
        Task<ChunkPipeline.Chunk> rent;
        using (var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken))
        {
            Publish(pipeline, 1);
            rent = Task.Run(pipeline.Rent, TestContext.Current.CancellationToken);
            (await StaysIncompleteAsync(rent)).ShouldBeTrue();

            // Act: how the decoder ends a pass: stop, wait for the threads, then dispose (at the end of the block).
            pipeline.Stop();
            await Should.ThrowAsync<OperationCanceledException>(() => rent);
        }

        // Assert
        rent.IsCompleted.ShouldBeTrue();
    }
}
