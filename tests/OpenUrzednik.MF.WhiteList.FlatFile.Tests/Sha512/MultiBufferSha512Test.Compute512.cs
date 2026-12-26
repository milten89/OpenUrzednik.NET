#if NET
using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Sha512;

public sealed partial class MultiBufferSha512Test
{
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    [InlineData(6, 3)]
    [InlineData(7, 3)]
    [InlineData(8, 3)]
    [InlineData(8, 1)]
    [InlineData(8, 2)]
    public void Compute512_EveryLaneCount_AgreesWithTheBclAndTheFusedChain(int count, int rounds)
    {
        // Arrange: software where the CPU has no AVX-512 (see the class comment); every lane count, each lane its own message.
        var messages = Messages(count, ChainInput.PairMessageLength);

        // Act
        var hashes = Pass(MultiBufferSha512.Lanes512, messages, ChainInput.PairMessageLength, count, rounds);

        // Assert
        hashes.Select(Hex).ShouldBe(Enumerable.Range(0, count).Select(i => Expected(Message(messages, ChainInput.PairMessageLength, i), rounds)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(18, 1)]
    [InlineData(55, 1)]
    [InlineData(56, 1)]
    [InlineData(63, 1)]
    [InlineData(64, 1)]
    [InlineData(110, 1)]
    [InlineData(111, 1)]
    [InlineData(0, 2)]
    [InlineData(111, 2)]
    public void Compute512_BlockBoundaryLength_AgreesWithTheBclAndTheFusedChain(int length, int rounds)
    {
        // Arrange: software where the CPU has no AVX-512; from no byte to the most one block holds with its padding (111), and each
        // side of the 64-byte half.
        var messages = Messages(MultiBufferSha512.Lanes512, length);

        // Act
        var hashes = Pass(MultiBufferSha512.Lanes512, messages, length, MultiBufferSha512.Lanes512, rounds);

        // Assert
        hashes.Select(Hex).ShouldBe(Enumerable.Range(0, MultiBufferSha512.Lanes512).Select(i => Expected(Message(messages, length, i), rounds)));
    }

    [Theory]
    [MemberData(nameof(CavpLengths))]
    public void Compute512_CavpVector_IsTheVectorDigestInEveryLane(int bits)
    {
        // Arrange
        SkipUnlessHardware(MultiBufferSha512.Lanes512);
        var (message, digest) = CavpVectors[bits];
        var messages = Enumerable.Repeat(message, MultiBufferSha512.Lanes512).SelectMany(bytes => bytes).ToArray();

        // Act
        var hashes = Pass(MultiBufferSha512.Lanes512, messages, message.Length, MultiBufferSha512.Lanes512, 1);

        // Assert
        hashes.Select(Hex).ShouldAllBe(hash => hash == digest);
    }

    [Fact]
    public async Task Compute512_MinistryTestPairs_GiveTheirHashesOfTheMinistryDay()
    {
        // Arrange: the 17 pairs (the virtual accounts as the day's mask shows them) with the day's 5,000 rounds, 8 per pass.
        SkipUnlessHardware(MultiBufferSha512.Lanes512);
        var (messages, expected, rounds) = await MinistryChainsAsync();

        // Act
        var hashes = new List<string>();
        for (var first = 0; first < expected.Count; first += MultiBufferSha512.Lanes512)
        {
            var count = Math.Min(MultiBufferSha512.Lanes512, expected.Count - first);
            var group = messages.AsSpan(first * ChainInput.PairMessageLength, count * ChainInput.PairMessageLength).ToArray();
            hashes.AddRange(Pass(MultiBufferSha512.Lanes512, group, ChainInput.PairMessageLength, count, rounds).Select(Hex));
        }

        // Assert
        for (var i = 0; i < expected.Count; i++)
            expected[i].ShouldContain(hashes[i]);
    }

    [Fact]
    public void Compute512_RandomMessages_AgreeWithTheBclAndTheFusedChain()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        SkipUnlessHardware(MultiBufferSha512.Lanes512);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Data, byte Count, byte Rounds)>();
        var property = Prop.ForAll(inputs, input => CheckRandomPass(MultiBufferSha512.Lanes512, input.Data, input.Count, input.Rounds));

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }
}
#endif
