using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public async Task Take_MoreBlocksThanThePool_SeesEveryBlockInOrder()
    {
        // Arrange: a pool of 3 blocks and 20 blocks through it, so every block is reused several times.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var consumer = Task.Run(() => TakeAll(pipeline), TestContext.Current.CancellationToken);

        // Act
        for (byte value = 1; value <= 20; value++)
            Publish(pipeline, value);
        pipeline.Complete();

        // Assert
        (await consumer).ShouldBe(Enumerable.Range(1, 20).Select(value => (byte)value).ToList());
    }

    [Fact]
    public void Take_AfterComplete_ReturnsTheBlocksThatAreLeftThenNull()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        Publish(pipeline, 7, length: 3);
        Publish(pipeline, 8);
        pipeline.Complete();

        // Act
        var first = pipeline.Take();
        var second = pipeline.Take();
        var end = pipeline.Take();
        var endAgain = pipeline.Take();

        // Assert
        first.ShouldNotBeNull().Length.ShouldBe(3);
        first.Buffer[0].ShouldBe((byte)7);
        second.ShouldNotBeNull().Length.ShouldBe(BlockLength);
        second.Buffer[0].ShouldBe((byte)8);
        end.ShouldBeNull();
        endAgain.ShouldBeNull();
    }

    [Fact]
    public void Take_ProducerFailed_ThrowsTheSameExceptionAfterTheBlocksThatAreLeft()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var failure = new IOException("the archive broke");
        Publish(pipeline, 5);
        pipeline.Fail(failure);

        // Act
        var chunk = pipeline.Take();
        var thrown = Should.Throw<IOException>(() => pipeline.Take());
        var thrownAgain = Should.Throw<IOException>(() => pipeline.Take());

        // Assert: never read as a plain end.
        chunk.ShouldNotBeNull().Buffer[0].ShouldBe((byte)5);
        thrown.ShouldBeSameAs(failure);
        thrownAgain.ShouldBeSameAs(failure);
    }

    [Fact]
    public void Take_FailureAfterTheBlocksCompleted_ReturnsNull()
    {
        // Arrange: the failure comes from the entry after the blocks.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        Publish(pipeline, 5);
        pipeline.Complete();
        pipeline.Fail(new IOException("the next entry broke"));

        // Act
        var chunk = pipeline.Take();
        var end = pipeline.Take();

        // Assert
        chunk.ShouldNotBeNull();
        end.ShouldBeNull();
    }

    [Fact]
    public void Take_FailureThenComplete_StillThrows()
    {
        // Arrange: the producer thread's finally block completes the pipeline after the failure it recorded.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var failure = new InvalidDataException("damaged");
        pipeline.Fail(failure);
        pipeline.Complete();

        // Act & Assert
        Should.Throw<InvalidDataException>(() => pipeline.Take()).ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task Take_NothingPublished_WaitsUntilAnEnd()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var take = Task.Run(() => pipeline.Take(), TestContext.Current.CancellationToken);

        // Act
        var waiting = await StaysIncompleteAsync(take);
        pipeline.Complete();

        // Assert
        waiting.ShouldBeTrue();
        (await take).ShouldBeNull();
    }

    [Fact]
    public async Task Take_Stopped_ThrowsOperationCanceledException()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        var take = Task.Run(() => pipeline.Take(), TestContext.Current.CancellationToken);
        (await StaysIncompleteAsync(take)).ShouldBeTrue();

        // Act
        pipeline.Stop();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => take);
    }

    [Fact]
    public async Task Take_TokenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        using var source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, source.Token);
        var take = Task.Run(() => pipeline.Take(), TestContext.Current.CancellationToken);
        (await StaysIncompleteAsync(take)).ShouldBeTrue();

        // Act
        await source.CancelAsync();

        // Assert: with the caller's token, as the single stream throws it.
        (await Should.ThrowAsync<OperationCanceledException>(() => take)).CancellationToken.ShouldBe(source.Token);
    }

    [Fact]
    public void Take_StoppedWithBlocksLeft_Throws()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        pipeline.Stop();

        // Act & Assert: a stopped pipeline hands out nothing more.
        Should.Throw<OperationCanceledException>(() => pipeline.Take());
    }
}
