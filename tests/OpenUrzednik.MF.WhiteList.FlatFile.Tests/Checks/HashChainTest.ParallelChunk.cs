using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Fact]
    public void ParallelChunk_Always_IsOneVector256PassWithVectorsElseOneChain()
    {
        // Act & Assert: .NET takes the CPU's widest pass up to four lanes; the netstandard2.0 build (.NET Framework) one fused chain.
#if NET
        HashChain.ParallelChunk.ShouldBe(HashChain.ParallelChunkFor(MultiBufferSha512.Widest));
#else
        HashChain.ParallelChunk.ShouldBe(1);
#endif
    }
}
