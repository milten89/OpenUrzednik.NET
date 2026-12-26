#if NET
using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.MultiBuffer;

// One pass: Compute512 (width 8) and Compute256 (width 4), each test once with the width as a parameter (Pass).
public sealed partial class MultiBufferSha512Test
{
    [Theory]
    [MemberData(nameof(LaneCounts))]
    public void Compute_EveryLaneCount_AgreesWithTheBclAndTheFusedChain(int width, int count, int rounds)
    {
        // Arrange: software where the CPU lacks the vectors (see the class comment); each lane its own message.
        var messages = Messages(count, ChainInput.PairMessageLength);

        // Act
        var hashes = Pass(width, messages, ChainInput.PairMessageLength, count, rounds);

        // Assert
        hashes.Select(Hex).ShouldBe(Enumerable.Range(0, count).Select(i => Expected(Message(messages, ChainInput.PairMessageLength, i), rounds)));
    }

    [Theory]
    [MemberData(nameof(BlockBoundaries))]
    public void Compute_BlockBoundaryLength_AgreesWithTheBclAndTheFusedChain(int width, int length, int rounds)
    {
        // Arrange: software where the CPU lacks the vectors.
        var messages = Messages(width, length);

        // Act
        var hashes = Pass(width, messages, length, width, rounds);

        // Assert
        hashes.Select(Hex).ShouldBe(Enumerable.Range(0, width).Select(i => Expected(Message(messages, length, i), rounds)));
    }

    [Theory]
    [MemberData(nameof(CavpCases))]
    public void Compute_CavpVector_IsTheVectorDigestInEveryLane(int width, int bits)
    {
        // Arrange: the software tests kill the mutants on any CPU; under Stryker this one would only make the time depend on it.
        Assert.SkipWhen(PropertyChecks.UnderStryker, SkippedUnderStryker);
        SkipUnlessHardware(width);
        var (message, digest) = Cavp[bits];
        var messages = Enumerable.Repeat(message, width).SelectMany(bytes => bytes).ToArray();

        // Act
        var hashes = Pass(width, messages, message.Length, width, 1);

        // Assert
        hashes.Select(Hex).ShouldAllBe(hash => hash == digest);
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public async Task Compute_MinistryTestPairs_GiveTheirHashesOfTheMinistryDay(int width)
    {
        // Arrange: the 17 pairs (the virtual accounts as the day's mask shows them) with the day's 5,000 rounds, `width` per pass.
        Assert.SkipWhen(PropertyChecks.UnderStryker, SkippedUnderStryker);
        SkipUnlessHardware(width);
        var (messages, expected, rounds) = await MinistryChainsAsync();

        // Act
        var hashes = new List<string>();
        for (var first = 0; first < expected.Count; first += width)
        {
            var count = Math.Min(width, expected.Count - first);
            var group = messages.AsSpan(first * ChainInput.PairMessageLength, count * ChainInput.PairMessageLength).ToArray();
            hashes.AddRange(Pass(width, group, ChainInput.PairMessageLength, count, rounds).Select(Hex));
        }

        // Assert
        for (var i = 0; i < expected.Count; i++)
            expected[i].ShouldContain(hashes[i]);
    }

    [Theory]
    [InlineData(MultiBufferSha512.Lanes512)]
    [InlineData(MultiBufferSha512.Lanes256)]
    public void Compute_RandomMessages_AgreeWithTheBclAndTheFusedChain(int width)
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        SkipUnlessHardware(width);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Data, byte Count, byte Rounds)>();
        var property = Prop.ForAll(inputs, input => CheckRandomPass(width, input.Data, input.Count, input.Rounds));

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }
}
#endif
