using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PipelineReadStreamTest
{
    [Fact]
    public async Task ReadAsync_Array_ReturnsTheBytesInOrder()
    {
        // Arrange
        var content = Sequence(10);
        using var pipeline = Pipeline(content);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var buffer = new byte[16];
        var total = 0;

        // Act
        int read;
        while ((read = await ReadArrayAsync(sut, buffer, total)) != 0)
            total += read;

        // Assert: reads of up to 3 bytes, each within a block, so 3, 1, 3, 1, 2.
        total.ShouldBe(10);
        buffer.AsSpan(0, 10).ToArray().ShouldBe(content);
    }

    [Fact]
    public async Task ReadAsync_Memory_ReturnsTheBytesInOrder()
    {
        // Arrange: the decoder's call (on netstandard2.0 through the polyfill, which takes the array overload).
        var content = Sequence(10);
        using var pipeline = Pipeline(content);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var buffer = new byte[16];
        var total = 0;

        // Act
        int read;
        while ((read = await sut.ReadAsync(buffer.AsMemory(total), TestContext.Current.CancellationToken)) != 0)
            total += read;

        // Assert
        total.ShouldBe(10);
        buffer.AsSpan(0, 10).ToArray().ShouldBe(content);
    }

    [Fact]
    public async Task ReadAsync_ArrayWithCancelledToken_ThrowsBeforeTakingABlock()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(4));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[4], 0, 4, new CancellationToken(canceled: true)));
        (await sut.ReadAsync(new byte[4].AsMemory(), TestContext.Current.CancellationToken)).ShouldBe(4);
    }

    [Fact]
    public async Task ReadAsync_MemoryWithCancelledToken_ThrowsBeforeTakingABlock()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(4));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.ReadAsync(new byte[4].AsMemory(), new CancellationToken(canceled: true)).AsTask());
        (await sut.ReadAsync(new byte[4].AsMemory(), TestContext.Current.CancellationToken)).ShouldBe(4);
    }

    // The array overload, as the decoder's netstandard2.0 build calls it through the polyfill; up to 3 bytes.
    private static Task<int> ReadArrayAsync(PipelineReadStream stream, byte[] buffer, int offset)
        => stream.ReadAsync(buffer, offset, 3, TestContext.Current.CancellationToken);

    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP013:Await in using", Justification = "The lambda's task completes before the using ends: the test awaits it.")]
    public async Task ReadAsync_PipelineStoppedWhileWaiting_ThrowsOperationCanceledException()
    {
        // Arrange: nothing published, so the read waits.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var read = Task.Run(() => sut.ReadAsync(new byte[4], 0, 4, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        // Act: the real clock is the point: only a delay can show that the read stays blocked while nothing is published.
        var delay = Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, TestContext.Current.CancellationToken);
        var waiting = await Task.WhenAny(read, delay) == delay;
        pipeline.Stop();

        // Assert
        waiting.ShouldBeTrue();
        await Should.ThrowAsync<OperationCanceledException>(() => read);
    }
}
