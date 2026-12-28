using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Theory]
    [InlineData(23, 6, 0, 0)]
    [InlineData(23, 6, 1, 3)]
    [InlineData(23, 6, 2, 7)]
    [InlineData(23, 6, 5, 19)]
    [InlineData(23, 6, 6, 23)]
    [InlineData(5, 2, 1, 2)]
    [InlineData(10_000, 10_000, 9_999, 9_999)]
    public void RunStart_CountWorkersAndWorker_SplitsEvenly(int count, int workers, int worker, int expected)
    {
        // Act & Assert
        HashChain.RunStart(count, workers, worker).ShouldBe(expected);
    }
}
