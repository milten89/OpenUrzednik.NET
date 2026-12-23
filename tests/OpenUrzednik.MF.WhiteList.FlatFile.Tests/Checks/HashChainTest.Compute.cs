using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public sealed partial class HashChainTest
{
    [Fact]
    public void Compute_OneRound_IsTheSha512OfTheMessage()
    {
        // Arrange
        var message = Ascii("20191121" + "9810000054");
        using var sha = SHA512.Create();

        // Act
        var hash = HashChain.Compute(message, 1);

        // Assert
        Bytes(hash).ShouldBe(sha.ComputeHash(message));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(5000)]
    public void Compute_SeveralRounds_HashesTheLowercaseHexOfEachRound(int rounds)
    {
        // Arrange
        const string message = "20191121" + "1120000322" + "83249000054243980827278527";

        // Act
        var hash = HashChain.Compute(Ascii(message), rounds);

        // Assert
        Hex(Bytes(hash)).ShouldBe(Hex(StoreDays.ReferenceChain(message, rounds)));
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
        var hash = HashChain.Compute(Ascii("20191121" + nip + account), day.TransformationCount);

        // Assert
        hashes.ShouldContain(Hex(Bytes(hash)));
    }
}
