using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Theory]
    [InlineData(0, 8, 4, 0)]
    [InlineData(1, 8, 4, 1)]
    [InlineData(4, 8, 4, 1)]
    [InlineData(5, 8, 4, 2)]
    [InlineData(23, 24, 4, 6)]
    [InlineData(24, 24, 4, 6)]
    [InlineData(23, 2, 4, 2)]
    [InlineData(23, 24, 1, 23)]
    [InlineData(23, 1, 1, 1)]
    [InlineData(9, 3, 8, 2)]
    [InlineData(16, 3, 8, 2)]
    [InlineData(17, 3, 8, 3)]
    public void Workers_CountParallelismAndMinChunk_IsTheRunsTheCountNeedsUpToTheParallelism(int count, int parallelism, int minChunk, int expected)
    {
        // Act & Assert
        HashChain.Workers(count, parallelism, minChunk).ShouldBe(expected);
    }
}
