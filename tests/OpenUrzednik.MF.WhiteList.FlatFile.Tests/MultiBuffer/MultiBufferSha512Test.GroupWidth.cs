#if NET
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

public sealed partial class MultiBufferSha512Test
{
    [Theory]
    [InlineData(1, 8, 1)]
    [InlineData(2, 8, 4)]
    [InlineData(4, 8, 4)]
    [InlineData(5, 8, 8)]
    [InlineData(8, 8, 8)]
    [InlineData(23, 8, 8)]
    [InlineData(1, 4, 1)]
    [InlineData(2, 4, 4)]
    [InlineData(4, 4, 4)]
    [InlineData(5, 4, 4)]
    [InlineData(23, 4, 4)]
    [InlineData(1, 1, 1)]
    [InlineData(2, 1, 1)]
    [InlineData(23, 1, 1)]
    public void GroupWidth_RemainingChains_IsTheCheapestPass(int remaining, int widest, int expected)
    {
        // Act: eight lanes for five chains or more, four for two to four, one chain alone (see MultiBufferSha512's remarks).
        var width = MultiBufferSha512.GroupWidth(remaining, ChainInput.PairMessageLength, widest);

        // Assert
        width.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(111, 8)]
    [InlineData(112, 1)]
    [InlineData(1000, 1)]
    public void GroupWidth_MessageLength_RunsLanesOnlyForOneBlock(int messageLength, int expected)
    {
        // Act
        var width = MultiBufferSha512.GroupWidth(MultiBufferSha512.Lanes512, messageLength, MultiBufferSha512.Lanes512);

        // Assert
        width.ShouldBe(expected);
    }
}
#endif
