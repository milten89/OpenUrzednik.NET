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
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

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
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        pipeline.Publish(pipeline.Rent(), 0);
        pipeline.Complete();
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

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
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        pipeline.Complete();
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        sut.TryBegin().ShouldBeFalse();
    }

    [Fact]
    public void TryBegin_ProducerFailedBeforeTheFirstBlock_ThrowsTheException()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, TestContext.Current.CancellationToken);
        var failure = new IOException("the archive broke");
        pipeline.Fail(failure);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act & Assert
        Should.Throw<IOException>(() => _ = sut.TryBegin()).ShouldBeSameAs(failure);
    }

    [Fact]
    public void TryBegin_ThenRead_HashesTheFirstBlockOnce()
    {
        // Arrange
        var content = Sequence(6);
        using var pipeline = Pipeline(content);
        using var sha = Sha512();
        using var sut = new PipelineReadStream(pipeline, sha);

        // Act
        sut.TryBegin();
        ReadAll(sut, 100);

        // Assert
        sha.GetHashAndReset().ShouldBe(SHA512.HashData(content));
    }
}
