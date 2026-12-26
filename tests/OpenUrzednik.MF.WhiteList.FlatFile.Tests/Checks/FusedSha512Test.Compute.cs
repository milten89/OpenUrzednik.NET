using System.Security.Cryptography;
using System.Text;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class FusedSha512Test
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 200;
    private const ulong FixedSeed = 477;

    [Theory]
    [InlineData("abc", 1, "ddaf35a193617abacc417349ae20413112e6fa4e89a97ea20a9eeee64b55d39a2192992a274fc1a836ba3c23a3feebbd454d4423643ce80e2a9ac94fa54ca49f")]
    [InlineData("abcdefghbcdefghicdefghijdefghijkefghijklfghijklmghijklmnhijklmnoijklmnopjklmnopqklmnopqrlmnopqrsmnopqrstnopqrstu", 1, "8e959b75dae313da8cf4f72814fc143f8f7779c6eb9f7fa17299aeadb6889018501d289e4900f7e4331b99dec4b5433ac7d329eeb6dd26545e96e55b874be909")]
    [InlineData("a", 1_000_000, "e718483d0ce769644e2e42c7bc15b4638e1f98b13b2044285632a803afa973ebde0ff244877ea60a4cb0432ce577c31beb009c5c2c49aa2e4eadb217ad8cc09b")]
    public void Compute_FipsExample_IsTheExampleDigest(string text, int repeat, string digest)
    {
        // Arrange: FIPS 180-4's examples (NIST's SHA-512 example values: one block, two blocks) and FIPS 180-2's million times "a".
        var message = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(text, repeat)));

        // Act
        var hash = Compute(message, 1);

        // Assert
        Hex(hash).ShouldBe(digest);
    }

    [Theory]
    [MemberData(nameof(CavpLengths))]
    public void Compute_CavpVector_IsTheVectorDigest(int bits)
    {
        // Arrange
        var (message, digest) = CavpVectors[bits];

        // Act
        var hash = Compute(message, 1);

        // Assert
        Hex(hash).ShouldBe(digest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(18)]
    [InlineData(44)]
    [InlineData(111)]
    [InlineData(112)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    [InlineData(239)]
    [InlineData(240)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(1000)]
    public void Compute_BlockBoundaryLength_IsTheBclSha512(int length)
    {
        // Arrange: the chain's two message lengths (date + NIP, date + NIP + account), and each side of where the padding needs a
        // second block (112 bytes into a block) and of the block boundaries.
        var message = Pattern(length);

        // Act
        var hash = Compute(message, 1);

        // Assert
        Hex(hash).ShouldBe(Hex(SHA512.HashData(message)));
    }

    [Theory]
    [InlineData(18, 2)]
    [InlineData(44, 2)]
    [InlineData(44, 3)]
    [InlineData(18, 17)]
    [InlineData(44, 5000)]
    public void Compute_SeveralRounds_IsTheReferenceChain(int length, int rounds)
    {
        // Arrange
        var message = Pattern(length);

        // Act
        var hash = Compute(message, rounds);

        // Assert
        Hex(hash).ShouldBe(Hex(StoreDays.ReferenceChain(message, rounds)));
    }

    [Theory]
    [InlineData(18, 1)]
    [InlineData(44, 2)]
    [InlineData(44, 5000)]
    [InlineData(200, 3)]
    public void Compute_SameMessage_AgreesWithTheHashChain(int length, int rounds)
    {
        // Arrange: on .NET the hash chain runs IncrementalHash, on netstandard2.0 this implementation.
        var message = Pattern(length);
        var chain = new byte[WhiteListFlatFileHash.Size];
        HashChain.Compute(message, rounds).CopyTo(chain);

        // Act
        var hash = Compute(message, rounds);

        // Assert
        Hex(hash).ShouldBe(Hex(chain));
    }

    [Fact]
    public void Compute_RandomMessages_AgreeWithTheBclAndTheHashChain()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Message, byte Rounds)>();
        var property = Prop.ForAll(inputs, input =>
        {
            // One to four rounds: the first is SHA-512 of any length, the others the fused 128-byte rounds.
            var rounds = 1 + (input.Rounds % 4);
            var expected = Hex(StoreDays.ReferenceChain(input.Message, rounds));
            var chain = new byte[WhiteListFlatFileHash.Size];
            HashChain.Compute(input.Message, rounds).CopyTo(chain);
            Hex(Compute(input.Message, rounds)).ShouldBe(expected);
            Hex(chain).ShouldBe(expected);
        });

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }

    [Theory]
    [MemberData(nameof(MinistryTestPairs.Direct), MemberType = typeof(MinistryTestPairs))]
    public async Task Compute_MinistryTestPair_GivesAHashOfTheMinistryDay(string nip, string account)
    {
        // Arrange
        using var directory = new TempDirectory();
        using var day = await StoreDays.MinistryAsync(directory);
        using var active = day.OpenActive();
        using var exempt = day.OpenExempt();
        var hashes = (await ReadAllAsync(active, 32)).Concat(await ReadAllAsync(exempt, 32)).Select(Hex).ToList();

        // Act
        var hash = Compute(Encoding.ASCII.GetBytes("20191121" + nip + account), day.TransformationCount);

        // Assert
        hashes.ShouldContain(Hex(hash));
    }

    [Theory]
    [MemberData(nameof(MinistryTestPairs.Virtual), MemberType = typeof(MinistryTestPairs))]
    public async Task Compute_MinistryVirtualAccountPair_GivesAnActiveHashOfTheMinistryDay(string nip, string account)
    {
        // Arrange: the account as the day's one mask shows it.
        using var directory = new TempDirectory();
        using var day = await StoreDays.MinistryAsync(directory);
        using var active = day.OpenActive();
        var hashes = (await ReadAllAsync(active, 32)).Select(Hex).ToList();
        var messages = MaskCandidates.Messages([ArchiveFixtures.Mask], account, Encoding.ASCII.GetBytes("20191121" + nip), out _);

        // Act
        var hash = Compute(messages, day.TransformationCount);

        // Assert
        hashes.ShouldContain(Hex(hash));
    }
}
