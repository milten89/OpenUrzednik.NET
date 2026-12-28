using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ChunkPipelineTest
{
    [Fact]
    public void ThrowIfFailed_NoFailure_DoesNothing()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        pipeline.Complete();

        // Act & Assert
        Should.NotThrow(pipeline.ThrowIfFailed);
    }

    [Fact]
    public void ThrowIfFailed_FailureAfterTheBlocksCompleted_ThrowsTheSameException()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        var failure = new IOException("the next entry broke");
        pipeline.Complete();
        pipeline.Fail(failure);

        // Act & Assert
        Should.Throw<IOException>(pipeline.ThrowIfFailed).ShouldBeSameAs(failure);
    }

    [Fact]
    public void ThrowIfFailed_Failure_KeepsTheOriginalStackTrace()
    {
        // Arrange
        using var pipeline = new ChunkPipeline(BlockLength, depth: 1, consumers: 1, TestContext.Current.CancellationToken);
        IOException failure;
        try
        {
            throw new IOException("the archive broke");
        }
        catch (IOException exception)
        {
            failure = exception;
        }

        pipeline.Fail(failure);

        // Act
        var thrown = Should.Throw<IOException>(pipeline.ThrowIfFailed);

        // Assert
        thrown.StackTrace!.ShouldContain(nameof(ThrowIfFailed_Failure_KeepsTheOriginalStackTrace));
    }
}
