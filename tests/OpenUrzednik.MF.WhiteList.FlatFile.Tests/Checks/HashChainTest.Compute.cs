using System.Security.Cryptography;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.TestCommon;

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
        // Act
        var hash = HashChain.Compute(message, 1);

        // Assert
        Bytes(hash).ShouldBe(SHA512.HashData(message));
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

#if NET
    [Fact]
    public void Compute_AnotherChainOnTheSameThread_AllocatesNothing()
    {
        // Arrange: the first chain creates the thread's IncrementalHash, every later one reuses it.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var message = Ascii("20191121" + "1120000322" + "83249000054243980827278527");
        var hash = default(WhiteListFlatFileHash);

        // Act
        var allocated = ThreadAllocations.Measure(() => hash = HashChain.Compute(message, 3));

        // Assert
        allocated.ShouldBe(0);
        Bytes(hash).ShouldBe(StoreDays.ReferenceChain("20191121" + "1120000322" + "83249000054243980827278527", 3));
    }

    [Fact]
    public void Compute_AnotherChainOnTheSameThread_ReusesTheThreadsHash()
    {
        // Arrange: the first chain on this thread leaves the thread's IncrementalHash in the field (or finds one an earlier test left).
        // An identity check, not an allocation one, so it kills the `??=` -> `=` mutant also under Stryker.NET, which skips the
        // allocation test above (#589).
        var message = Ascii("20191121" + "1120000322");
        HashChain.Compute(message, 2);
        var field = typeof(HashChain).GetField("Sha", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var first = field.GetValue(null);

        // Act
        var hash = HashChain.Compute(message, 2);

        // Assert
        first.ShouldNotBeNull();
        field.GetValue(null).ShouldBeSameAs(first, "a later chain on the thread reuses its IncrementalHash instead of creating one");
        Bytes(hash).ShouldBe(StoreDays.ReferenceChain("20191121" + "1120000322", 2));
    }

    [Fact]
    public void Compute_ChainAfterOneThatThrew_StartsWithANewHash()
    {
        // Arrange: the thread's IncrementalHash, disposed, so the next chain throws in AppendData.
        var message = Ascii("20191121" + "1120000322");
        HashChain.Compute(message, 2);
        var field = typeof(HashChain).GetField("Sha", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        ((IDisposable)field.GetValue(null)!).Dispose();
        Should.Throw<ObjectDisposedException>(() => HashChain.Compute(message, 2));

        // Act
        var hash = HashChain.Compute(message, 2);

        // Assert
        Bytes(hash).ShouldBe(StoreDays.ReferenceChain("20191121" + "1120000322", 2));
    }

#endif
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
