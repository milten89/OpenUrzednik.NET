using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PipelineReadStreamTest
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(100)]
    public void Read_Blocks_ReturnsTheBytesInOrder(int size)
    {
        // Arrange: 10 bytes in blocks of 4, 4 and 2.
        var content = Sequence(10);
        using var pipeline = Pipeline(content);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (_, bytes) = ReadAll(sut, size);

        // Assert
        bytes.ShouldBe(content);
    }

    [Fact]
    public void Read_BufferLargerThanABlock_ReturnsOneBlockAtATime()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(10));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (reads, _) = ReadAll(sut, 100);

        // Assert
        reads.ShouldBe([4, 4, 2]);
    }

    [Fact]
    public void Read_BufferSmallerThanABlock_ReturnsTheRestOfTheBlockNext()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(8));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (reads, _) = ReadAll(sut, 3);

        // Assert
        reads.ShouldBe([3, 1, 3, 1]);
    }

    [Fact]
    public void Read_OffsetBuffer_FillsOnlyItsRange()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(4));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var buffer = new byte[8];

        // Act
        var read = sut.Read(buffer, 2, 3);

        // Assert
        read.ShouldBe(3);
        buffer.ShouldBe([0, 0, 1, 2, 3, 0, 0, 0]);
    }

    [Fact]
    public void Read_ZeroCount_ReturnsZeroWithoutWaitingForABlock()
    {
        // Arrange: nothing published and nothing completed, so a read that waited would never return.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        sut.Read(new byte[4], 0, 0).ShouldBe(0);
    }

    [Fact]
    public void Read_AfterTheEnd_ReturnsZeroEachTime()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(1));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var buffer = new byte[4];

        // Act
        var first = sut.Read(buffer, 0, 4);
        var end = sut.Read(buffer, 0, 4);
        var endAgain = sut.Read(buffer, 0, 4);

        // Assert
        first.ShouldBe(1);
        end.ShouldBe(0);
        endAgain.ShouldBe(0);
    }

    [Fact]
    public void Read_EmptyBlocksAmongTheData_SkipsThem()
    {
        // Arrange: an empty first block (the producer's "the JSON has begun") and an empty block in the middle.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 4, TestContext.Current.CancellationToken);
        var lengths = new[] { 0, 2, 0, 3 };
        foreach (var length in lengths)
        {
            var chunk = pipeline.Rent();
            chunk.Buffer.AsSpan().Fill((byte)(length + 10));
            pipeline.Publish(chunk, length);
        }

        pipeline.Complete();
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (_, bytes) = ReadAll(sut, 100);

        // Assert
        bytes.ShouldBe([12, 12, 13, 13, 13]);
    }

    [Fact]
    public void Read_ProducerFailedAfterSomeBlocks_ReturnsThemThenThrowsTheException()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 4, TestContext.Current.CancellationToken);
        var chunk = pipeline.Rent();
        chunk.Buffer.AsSpan().Fill(9);
        pipeline.Publish(chunk, BlockLength);
        var failure = new IOException("the archive broke");
        pipeline.Fail(failure);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        var buffer = new byte[BlockLength];

        // Act
        var read = sut.Read(buffer, 0, BlockLength);
        var thrown = Should.Throw<IOException>(() => sut.Read(buffer, 0, BlockLength));

        // Assert: the end of the data is never a plain end.
        read.ShouldBe(BlockLength);
        thrown.ShouldBeSameAs(failure);
    }

    [Fact]
    public void Read_ShortLastBlock_HashesEveryByteOfEveryBlockOnce()
    {
        // Arrange: 10 bytes, the last block short.
        var content = Sequence(10);
        using var pipeline = Pipeline(content);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (_, bytes) = ReadAll(sut, 3);

        // Assert
        bytes.ShouldBe(content);
        sha.GetHashAndReset().ShouldBe(SHA512.HashData(content));
    }

    [Fact]
    public void Read_BlocksReleased_LetAProducerWithASmallPoolFinish()
    {
        // Arrange: a pool of 2 blocks for 50 blocks, published from another thread.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 2, TestContext.Current.CancellationToken);
        var content = Sequence(200);
        var producer = Task.Run(() =>
        {
            for (var offset = 0; offset < content.Length; offset += BlockLength)
            {
                var chunk = pipeline.Rent();
                content.AsSpan(offset, BlockLength).CopyTo(chunk.Buffer);
                pipeline.Publish(chunk, BlockLength);
            }

            pipeline.Complete();
        }, TestContext.Current.CancellationToken);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        var (_, bytes) = ReadAll(sut, 7);

        // Assert
        bytes.ShouldBe(content);
        producer.IsCompleted.ShouldBeTrue();
    }

#if NET
    [Fact]
    public void Read_Span_ReturnsTheBytesInOrder()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(6));
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);
        Span<byte> buffer = stackalloc byte[8];

        // Act
        var first = sut.Read(buffer);
        var second = sut.Read(buffer[first..]);
        var end = sut.Read(buffer);

        // Assert
        first.ShouldBe(4);
        second.ShouldBe(2);
        end.ShouldBe(0);
        buffer[..6].ToArray().ShouldBe(Sequence(6));
    }
#endif
}
