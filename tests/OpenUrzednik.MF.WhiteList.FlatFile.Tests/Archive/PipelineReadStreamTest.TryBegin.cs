using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PipelineReadStreamTest
{
    [Fact]
    public void TryBegin_FirstBlockPublished_ReturnsTrueAndKeepsTheBlockForReading()
    {
        // Arrange
        using var pipeline = Pipeline(Sequence(6));
        using var sut = new PipelineReadStream(pipeline, 0, hash: null);

        // Act
        var begun = sut.TryBegin();
        var (_, bytes) = ReadAll(sut, 100);

        // Assert
        begun.ShouldBeTrue();
        bytes.ShouldBe(Sequence(6));
    }

    [Fact]
    public void TryBegin_EmptyFirstBlock_ReturnsTrue()
    {
        // Arrange: the producer opened an empty JSON entry.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        pipeline.Publish(pipeline.Rent(), 0);
        pipeline.Complete();
        using var sut = new PipelineReadStream(pipeline, 0, hash: null);

        // Act
        var begun = sut.TryBegin();
        var (reads, _) = ReadAll(sut, 4);

        // Assert
        begun.ShouldBeTrue();
        reads.ShouldBeEmpty();
    }

    [Fact]
    public void TryBegin_EndedBeforeTheFirstBlock_ReturnsFalse()
    {
        // Arrange: a .sha512sum entry that is invalid, before the JSON.
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        pipeline.Complete();
        using var sut = new PipelineReadStream(pipeline, 0, hash: null);

        // Act & Assert
        sut.TryBegin().ShouldBeFalse();
    }

    [Fact]
    public void TryBegin_ProducerFailedBeforeTheFirstBlock_ThrowsTheException()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        var failure = new IOException("the archive broke");
        pipeline.Fail(failure);
        using var sut = new PipelineReadStream(pipeline, 0, hash: null);

        // Act & Assert
        Should.Throw<IOException>(() => _ = sut.TryBegin()).ShouldBeSameAs(failure);
    }

    [Fact]
    public void TryBegin_WithAHash_HashesTheFirstBlockOnce()
    {
        // Arrange
        var content = Sequence(6);
        using var pipeline = Pipeline(content);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var sut = new PipelineReadStream(pipeline, 0, sha);

        // Act
        sut.TryBegin();
        ReadAll(sut, 100);

        // Assert
        sha.GetHashAndReset().ShouldBe(SHA512.HashData(content));
    }
}
