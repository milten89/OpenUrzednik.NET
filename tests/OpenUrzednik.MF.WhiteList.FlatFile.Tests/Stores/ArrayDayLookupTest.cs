using System.Diagnostics.CodeAnalysis;

using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
#if NET
using OpenUrzednik.TestCommon;
#endif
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
            var posts = await YieldSchedule.CountPostsAsync(
#pragma warning disable IDISP003 // read is null until this call; the lookup it completes with is disposed below.
                () => read = ArrayDayLookup.ReadAsync(Info(3, 2), activeReader, exemptReader, TestContext.Current.CancellationToken), schedule);
#pragma warning restore IDISP003

            // Assert
            posts.ShouldBe(0, Invariant($"read {yieldAt}"));
            using var lookup = await read!;
            lookup.Find([StoreDays.Hash(exempt[1])]).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        }
    }

    [Fact]
    public async Task ReadAsync_DamagedRunsInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: readers of one block (64 hashes) per read, so the reads before a damaged run, of the run itself and after it each
        // reach the stream; each run makes one of them late (#553).
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 200);
        var exempt = SortedHashes(faker, 2);
        WhiteListFlatFileDay.DamagedRun[] runs = [new(64, 100, 8192)];
        var counted = new YieldSchedule(0);
        using var countingLookup = await ArrayDayLookup.ReadAsync(Info(200, 2), () => Reader(active, counted, 4096), () => Reader(exempt, counted, 4096),
            runs, Array.Empty<WhiteListFlatFileDay.DamagedRun>(), TestContext.Current.CancellationToken);

        for (var yieldAt = 1; yieldAt <= counted.Calls; yieldAt++)
        {
            var schedule = new YieldSchedule(yieldAt);
            Task<ArrayDayLookup>? read = null;

            // Act
            var posts = await YieldSchedule.CountPostsAsync(
#pragma warning disable IDISP003 // read is null until this call; the lookup it completes with is disposed below.
                () => read = ArrayDayLookup.ReadAsync(Info(200, 2), () => Reader(active, schedule, 4096), () => Reader(exempt, schedule, 4096), runs,
                    Array.Empty<WhiteListFlatFileDay.DamagedRun>(), TestContext.Current.CancellationToken), schedule);
#pragma warning restore IDISP003

            // Assert
            posts.ShouldBe(0, Invariant($"read {yieldAt} of {counted.Calls}"));
            using var lookup = await read!;
            Find(lookup, active[100]).ShouldBe("damaged 8192");
            Find(lookup, active[199]).ShouldBe("active");
        }

        counted.Calls.ShouldBeGreaterThan(4);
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

    [Fact]
    public async Task ReadAsync_DamagedRuns_LeavesTheirHashesOutAndFailsTheLookupsWhereTheyWere()
    {
        // Arrange: runs at the list's start, in its middle (longer than one skip of 64) and at its end (shorter), as #553's days have.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 300);
        WhiteListFlatFileDay.DamagedRun[] runs = [new(0, 64, 4096), new(128, 100, 12288), new(256, 44, 20480)];

        // Act
        using var lookup = await ArrayDayLookup.ReadAsync(Info(300, 0), () => Reader(active), () => Reader([]), runs,
            Array.Empty<WhiteListFlatFileDay.DamagedRun>(), TestContext.Current.CancellationToken);

        // Assert: kept hashes match; a damaged one, or a missing one between the kept hashes around a run, fails with the run's block.
        foreach (var index in new[] { 64, 100, 127, 228, 255 })
            Find(lookup, active[index]).ShouldBe("active", Invariant($"hash {index}"));
        foreach (var (index, offset) in new[] { (0, 4096), (63, 4096), (128, 12288), (227, 12288), (256, 20480), (299, 20480) })
            Find(lookup, active[index]).ShouldBe(Invariant($"damaged {offset}"), Invariant($"hash {index}"));
        Find(lookup, Neighbour(active[0], -1)).ShouldBe("damaged 4096");
        Find(lookup, Neighbour(active[127], 1)).ShouldBe("damaged 12288");
        Find(lookup, Neighbour(active[228], -1)).ShouldBe("damaged 12288");
        Find(lookup, Neighbour(active[299], 1)).ShouldBe("damaged 20480");
        Find(lookup, Neighbour(active[64], -1)).ShouldBe("damaged 4096");
        Find(lookup, Neighbour(active[64], 1)).ShouldBe("none");
        Find(lookup, Neighbour(active[255], 1)).ShouldBe("damaged 20480");
        Find(lookup, Neighbour(active[255], -1)).ShouldBe("none");
    }

    [Fact]
    public async Task ReadAsync_DamagedRunOfTheExemptList_FailsOnlyItsLookups()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);
        var exempt = SortedHashes(faker, 100);
        WhiteListFlatFileDay.DamagedRun[] runs = [new(36, 64, 8192)];

        // Act
        using var lookup = await ArrayDayLookup.ReadAsync(Info(2, 100), () => Reader(active), () => Reader(exempt),
            Array.Empty<WhiteListFlatFileDay.DamagedRun>(), runs, TestContext.Current.CancellationToken);

        // Assert
        Find(lookup, active[1]).ShouldBe("active");
        Find(lookup, exempt[35]).ShouldBe("exempt");
        Find(lookup, exempt[36]).ShouldBe("damaged 8192");
        Find(lookup, exempt[99]).ShouldBe("damaged 8192");
        Find(lookup, Neighbour(exempt[35], 1)).ShouldBe("damaged 8192");
        Find(lookup, Neighbour(exempt[35], -1)).ShouldBe("none");
    }

    [Fact]
    public async Task ReadAsync_ListEndingInADamagedRun_ThrowsEndOfStreamException()
    {
        // Arrange: the reader holds 7 of the 10 hashes the day counts, and the run to skip is hashes 5 to 9.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 7);
        WhiteListFlatFileDay.DamagedRun[] runs = [new(5, 5, 4096)];

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(() => ArrayDayLookup.ReadAsync(Info(10, 0), () => Reader(active), () => Reader([]), runs,
            Array.Empty<WhiteListFlatFileDay.DamagedRun>(), TestContext.Current.CancellationToken));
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

    // The outcome of one lookup: active, exempt, none, or damaged with the block's offset.
    private static string Find(ArrayDayLookup lookup, byte[] hash)
    {
        var result = lookup.Find([StoreDays.Hash(hash)]);
        if (result.IsFailure)
            return Invariant($"damaged {result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset}");
        if (result.Value == WhiteListFlatFileMatch.None)
            return "none";
        return result.Value == WhiteListFlatFileMatch.Active(0) ? "active" : "exempt";
    }

    private static WhiteListFlatFileDayInfo Info(long activeCount, long exemptCount) => new(SampleDay.ToPublicDate(), 5000, [], activeCount, exemptCount);

    // A reader of the hashes, one after another from the stream's start, `bufferLength` bytes per read, its reads late as `schedule` says.
    private static WhiteListFlatFileHashReader Reader(byte[][] hashes, YieldSchedule? schedule = null, int bufferLength = 64 * 1024)
    {
        var bytes = hashes.SelectMany(hash => hash).ToArray();
        return new WhiteListFlatFileHashReader(() => new YieldingStream(new MemoryStream(bytes), schedule ?? new YieldSchedule(0)), 0, hashes.Length, 0,
            bufferLength);
    }
}
