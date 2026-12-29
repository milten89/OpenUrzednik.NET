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
        var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);

        // Act
        pipeline.Dispose();

        // Assert
        Should.Throw<ObjectDisposedException>(pipeline.Rent);
        Should.Throw<ObjectDisposedException>(() => pipeline.Take());
        Should.Throw<ObjectDisposedException>(pipeline.Stop);
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test is what a disposed pipeline does.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test calls Dispose itself: it is the call under test.")]
    public void Dispose_Always_ClosesThePool()
    {
        // Arrange
        var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);
        var chunk = pipeline.Rent();

        // Act
        // codeql[cs/dispose-not-called-on-throw] the Rent above takes a block from the full pool of a new pipeline and can't throw
        pipeline.Dispose();

        // Assert: a block can't go back to the pool.
        Should.Throw<ObjectDisposedException>(() => pipeline.Release(chunk));
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP016:Don't use disposed instance", Justification = "The test is what a disposed pipeline does.")]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP017:Prefer using", Justification = "The test calls Dispose itself: it is the call under test.")]
    public void Dispose_Always_ClosesTheQueueOfBlocks()
    {
        // Arrange
        var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);

        // Act
        pipeline.Dispose();

        // Assert: nothing can end the queue of published blocks.
        Should.Throw<ObjectDisposedException>(() => pipeline.Fail(new IOException("too late")));
    }

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The task awaited in the block is the one the block's pipeline is disposed after: its end is what the test shows.")]
    public async Task Dispose_AfterStopWhileTheProducerWaited_DoesNotThrow()
    {
        // Arrange: a producer blocked in Rent.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        var rent = Task.Run(pipeline.Rent, TestContext.Current.CancellationToken);
        (await StaysIncompleteAsync(rent)).ShouldBeTrue();

        // Act & Assert: how the decoder ends a pass: stop, wait for the producer, then dispose (at the end of the test), which doesn't
        // throw.
        pipeline.Stop();
        await Should.ThrowAsync<OperationCanceledException>(() => rent);
    }
}
