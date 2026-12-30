using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The memory store's day: both lists read whole into arrays (the store's contract tests cover its lookups).
public sealed class ArrayDayLookupTest
{
    [Fact]
    public async Task ReadAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: each run makes one read of either list late, so every await on the way to it starts on the caller's context.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        var exempt = SortedHashes(faker, 2);

        for (var yieldAt = 1; yieldAt <= 6; yieldAt++)
        {
            var schedule = new YieldSchedule(yieldAt);
            using var activeReader = Reader(active, schedule);
            using var exemptReader = Reader(exempt, schedule);
            Task<ArrayDayLookup>? read = null;

            // Act
            var posts = await CountingSynchronizationContext.CountPostsAsync(
#pragma warning disable IDISP003 // read is null until this call; the lookup it completes with is disposed below.
                () => read = ArrayDayLookup.ReadAsync(Info(3, 2), activeReader, exemptReader, TestContext.Current.CancellationToken));
#pragma warning restore IDISP003

            // Assert
            posts.ShouldBe(0, Invariant($"read {yieldAt}"));
            using var lookup = await read!;
            lookup.Find([StoreDays.Hash(exempt[1])]).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        }
    }

    [Fact]
    public async Task ReadAsync_ListLongerThanOneBatch_ReadsItWhole()
    {
        // Arrange: more hashes than one read of 65,536 asks for.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 70_000);

        using var activeReader = Reader(active);
        using var exemptReader = Reader([]);

        // Act
        using var lookup = await ArrayDayLookup.ReadAsync(Info(active.Length, 0), activeReader, exemptReader, TestContext.Current.CancellationToken);

        // Assert
        foreach (var index in new[] { 0, 65_535, 65_536, 69_999 })
            lookup.Find([StoreDays.Hash(active[index])]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0), Invariant($"hash {index}"));
    }

    [Fact]
    public async Task ReadAsync_ListShorterThanItsCount_ThrowsEndOfStreamException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);
        using var activeReader = Reader(active);
        using var exemptReader = Reader([]);

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(
            () => ArrayDayLookup.ReadAsync(Info(3, 0), activeReader, exemptReader, TestContext.Current.CancellationToken));
    }

    [SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The call throws before it returns a ValueTask: there is nothing to await.")]
    [Fact]
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP011:Don't return disposed instance", Justification = "The factory returns the reader before the using ends; the test checks that ReadAsync disposes it.")]
    public async Task ReadAsync_ExemptReaderCantBeOpened_ClosesTheActiveReader()
    {
        // Arrange
        using var active = Reader([]);

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => ArrayDayLookup.ReadAsync(Info(0, 0), () => active, () => throw new IOException("Disk."),
            TestContext.Current.CancellationToken));
        Should.Throw<ObjectDisposedException>(() => active.ReadAsync(new WhiteListFlatFileHash[1], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadAsync_BothReadersOpen_ReadsThemWithoutClosingEarly()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);

        // Act
        using var lookup = await ArrayDayLookup.ReadAsync(Info(2, 0), () => Reader(active), () => Reader([]), TestContext.Current.CancellationToken);

        // Assert
        lookup.Find([WhiteListFlatFileHash.FromBytes(active[1])]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

#if NET
    // The memory store's lookup allocates nothing per call: the prefix index's bucket is a span of the array (performance.md, #541).
    [Fact]
    public async Task Find_ActiveExemptAndMissingHashes_AllocatesNothing()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 300);
        var exempt = SortedHashes(faker, 30);
        using var activeReader = Reader(active);
        using var exemptReader = Reader(exempt);
        using var lookup = await ArrayDayLookup.ReadAsync(Info(active.Length, exempt.Length), activeReader, exemptReader, TestContext.Current.CancellationToken);
        WhiteListFlatFileHash[] activeHashes = [StoreDays.Hash(active[150])];
        WhiteListFlatFileHash[] exemptHashes = [StoreDays.Hash(exempt[15])];
        WhiteListFlatFileHash[] missingHashes = [StoreDays.Hash(Neighbour(active[150], 1))];

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            lookup.Find(activeHashes);
            lookup.Find(exemptHashes);
            lookup.Find(missingHashes);
        });

        // Assert
        allocated.ShouldBe(0, "a lookup allocates nothing per call: no result object, no enumerator, no array copy (performance.md)");
    }
#endif

    private static WhiteListFlatFileDayInfo Info(long activeCount, long exemptCount) => new(SampleDay.ToPublicDate(), 5000, [], activeCount, exemptCount);

    // A reader of the hashes, one after another from the stream's start, its reads late as `schedule` says.
    private static WhiteListFlatFileHashReader Reader(byte[][] hashes, YieldSchedule? schedule = null)
    {
        var bytes = hashes.SelectMany(hash => hash).ToArray();
        return new WhiteListFlatFileHashReader(() => new YieldingStream(new MemoryStream(bytes), schedule ?? new YieldSchedule(0)), 0, hashes.Length, 0,
            64 * 1024);
    }
}
