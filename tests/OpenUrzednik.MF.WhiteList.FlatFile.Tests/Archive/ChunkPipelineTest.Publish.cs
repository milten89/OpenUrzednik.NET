using System.Runtime.CompilerServices;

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

    [Fact]
    public async Task Publish_StoppedWhilePublishing_ThrowsOnlyOperationCanceledException()
    {
        // A producer that publishes as fast as it can, stopped from another thread after a different number of blocks each time: the
        // producer sees only the cancellation, never the completed queue's InvalidOperationException. That exception needs the whole
        // stop to land between an add's check of the token and its check of the queue's end, so it takes the producer's thread being
        // preempted there: the publish before the lock passed 3 × 500 runs too. The test guards the outcome; the lock in Publish is
        // what rules the race out.
        for (var run = 0; run < 500; run++)
        {
            // Arrange
            using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
            var chunk = pipeline.Rent();
            var published = new StrongBox<int>();
            var producer = Task.Run(() => PublishUntilStopped(pipeline, chunk, published), TestContext.Current.CancellationToken);
            var before = run % 16 + 1;
            while (Volatile.Read(ref published.Value) < before && !producer.IsCompleted)
            {
                // Spins: the stop must come while the producer publishes.
            }

            // Act
            pipeline.Stop();

            // Assert
            await Should.ThrowAsync<OperationCanceledException>(() => producer);
        }
    }

    // Publishes until the stop throws; the stop comes after at most 16 blocks, long before the bound.
    private static void PublishUntilStopped(ChunkPipeline pipeline, ChunkPipeline.Chunk chunk, StrongBox<int> published)
    {
        for (var i = 0; i < 1_000_000; i++)
        {
            pipeline.Publish(chunk, BlockLength);
            Interlocked.Increment(ref published.Value);
        }

        throw new InvalidOperationException("The pipeline wasn't stopped.");
    }
}
