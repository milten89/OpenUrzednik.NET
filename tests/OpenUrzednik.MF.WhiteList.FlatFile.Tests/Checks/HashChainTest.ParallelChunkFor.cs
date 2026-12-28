#if NET
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Theory]
    [InlineData(MultiBufferSha512.Lanes512, MultiBufferSha512.Lanes256)]
    [InlineData(MultiBufferSha512.Lanes256, MultiBufferSha512.Lanes256)]
    [InlineData(1, 1)]
    public void ParallelChunkFor_Widest_IsAtMostOneVector256Pass(int widest, int expected)
    {
        // Act & Assert: #464 measured four lanes per thread faster than eight across the cores.
        HashChain.ParallelChunkFor(widest).ShouldBe(expected);
    }
}
#endif
