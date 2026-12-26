#if NET
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

public sealed partial class MultiBufferSha512Test
{
    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 8)]
    [InlineData(2, 8)]
    [InlineData(4, 8)]
    [InlineData(5, 8)]
    [InlineData(9, 8)]
    [InlineData(13, 8)]
    [InlineData(17, 8)]
    [InlineData(1, 4)]
    [InlineData(3, 4)]
    [InlineData(9, 4)]
    [InlineData(3, 1)]
    public void ComputeAll_MessagesAndWidest_ComputesEachInOrder(int count, int widest)
    {
        // Arrange: software where the CPU lacks the vectors; buffers of exactly the messages and hashes, so a pass that reads or
        // writes past them throws.
        var messages = Messages(count, ChainInput.PairMessageLength);
        var hashes = new WhiteListFlatFileHash[count];

        // Act
        MultiBufferSha512.ComputeAll(messages, ChainInput.PairMessageLength, 2, hashes, widest);

        // Assert
        hashes.Select(Bytes).Select(Hex).ShouldBe(Enumerable.Range(0, count).Select(i => Expected(Message(messages, ChainInput.PairMessageLength, i), 2)));
    }

    [Theory]
    [InlineData(111)]
    [InlineData(112)]
    [InlineData(200)]
    public void ComputeAll_MessageOfAnyLength_ComputesItsChain(int length)
    {
        // Arrange: up to 111 bytes in lanes, longer ones (two blocks and more) through the chain of one message.
        var messages = Messages(MultiBufferSha512.Lanes512, length);
        var hashes = new WhiteListFlatFileHash[MultiBufferSha512.Lanes512];

        // Act
        MultiBufferSha512.ComputeAll(messages, length, 2, hashes, MultiBufferSha512.Lanes512);

        // Assert
        hashes.Select(Bytes).Select(Hex).ShouldBe(Enumerable.Range(0, MultiBufferSha512.Lanes512).Select(i => Expected(Message(messages, length, i), 2)));
    }
}
#endif
