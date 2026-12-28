using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public async Task Take_TwoConsumers_EachSeesEveryBlockInOrder()
    {
        // Arrange: a pool of 3 blocks and 20 blocks through it, so every block is reused several times.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 2, TestContext.Current.CancellationToken);
        var first = Task.Run(() => TakeAll(pipeline, 0), TestContext.Current.CancellationToken);
        var second = Task.Run(() => TakeAll(pipeline, 1), TestContext.Current.CancellationToken);

        // Act
        for (byte value = 1; value <= 20; value++)
            Publish(pipeline, value);
        pipeline.Complete();

        // Assert
        var expected = Enumerable.Range(1, 20).Select(value => (byte)value).ToList();
        (await first).ShouldBe(expected);
        (await second).ShouldBe(expected);
    }

    [Fact]
    public void Take_AfterComplete_ReturnsTheBlocksThatAreLeftThenNull()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 7, length: 3);
        Publish(pipeline, 8);
        pipeline.Complete();

        // Act
        var first = pipeline.Take(0);
        var second = pipeline.Take(0);
        var end = pipeline.Take(0);
        var endAgain = pipeline.Take(0);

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
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 2, TestContext.Current.CancellationToken);
        var failure = new IOException("the archive broke");
        Publish(pipeline, 5);
        pipeline.Fail(failure);

        // Act
        var chunk = pipeline.Take(0);
        var thrown = Should.Throw<IOException>(() => pipeline.Take(0));
        var thrownAgain = Should.Throw<IOException>(() => pipeline.Take(0));
        var otherConsumer = Should.Throw<IOException>(() =>
        {
            pipeline.Take(1);
            pipeline.Take(1);
        });

        // Assert: never read as a plain end.
        chunk.ShouldNotBeNull().Buffer[0].ShouldBe((byte)5);
        thrown.ShouldBeSameAs(failure);
        thrownAgain.ShouldBeSameAs(failure);
        otherConsumer.ShouldBeSameAs(failure);
    }

    [Fact]
    public void Take_FailureAfterTheBlocksCompleted_ReturnsNull()
    {
        // Arrange: the failure comes from the entry after the blocks.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 5);
        pipeline.Complete();
        pipeline.Fail(new IOException("the next entry broke"));

        // Act
        var chunk = pipeline.Take(0);
        var end = pipeline.Take(0);

        // Assert
        chunk.ShouldNotBeNull();
        end.ShouldBeNull();
    }

    [Fact]
    public void Take_FailureThenComplete_StillThrows()
    {
        // Arrange: the producer thread's finally block completes the pipeline after the failure it recorded.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        var failure = new InvalidDataException("damaged");
        pipeline.Fail(failure);
        pipeline.Complete();

        // Act & Assert
        Should.Throw<InvalidDataException>(() => pipeline.Take(0)).ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task Take_NothingPublished_WaitsUntilAnEnd()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        var take = Task.Run(() => pipeline.Take(0), TestContext.Current.CancellationToken);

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
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        var take = Task.Run(() => pipeline.Take(0), TestContext.Current.CancellationToken);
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
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, source.Token);
        var take = Task.Run(() => pipeline.Take(0), TestContext.Current.CancellationToken);
        (await StaysIncompleteAsync(take)).ShouldBeTrue();

        // Act
        await source.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => take);
    }

    [Fact]
    public void Take_StoppedWithBlocksLeft_Throws()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 3, consumers: 1, TestContext.Current.CancellationToken);
        Publish(pipeline, 1);
        pipeline.Stop();

        // Act & Assert: a stopped pipeline hands out nothing more.
        Should.Throw<OperationCanceledException>(() => pipeline.Take(0));
    }
}
