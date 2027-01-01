using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
#if NET
using OpenUrzednik.TestCommon;
#endif
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The lookup's own guards: an index that doesn't fit its list (a file rewritten with its checksums, which the per-block checks can't
// see), and the per-block checks of #506 on the day of BlockDays.CreateAsync, each block checked against the table the first time a lookup
// reads it. These tests map a damaged file directly, without the store.
public sealed partial class MappedDayLookupTest
{
    [Fact]
    public async Task Find_ActiveIndexPastTheList_ReturnsHeaderInvalid()
    {
        // Arrange: every slot past the list's end, with the checksums written anew.
        var (path, active, _) = await MinistryCopyAsync();
        var layout = Layout(path);
        Overwrite(path, layout.ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
        BlockDays.RewriteChecksums(path);
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task Find_ExemptBucketReversed_ReturnsHeaderInvalid()
    {
        // Arrange: the exempt hash's slot ends its bucket before it starts, with the checksums written anew.
        var (path, _, exempt) = await MinistryCopyAsync();
        var bytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(bytes);
        var slot = DayCorruptions.Prefix(bytes);
        Overwrite(path, Layout(path).ExemptIndexOffset + (slot * 4L), [2, 0, 0, 0, 1, 0, 0, 0]);
        BlockDays.RewriteChecksums(path);
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([exempt[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    public async Task Find_IndexesFitTheirLists_FindsBothLists()
    {
        // Arrange
        var (path, active, exempt) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var activeMatch = lookup.Find([active[active.Count - 1]]);
        var exemptMatch = lookup.Find([exempt[exempt.Count - 1]]);

        // Assert
        activeMatch.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        exemptMatch.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

    [Fact]
    public async Task Find_HashNotInItsNonEmptyBuckets_ReturnsNone()
    {
        // Arrange: active hash 10 and exempt hash 50 with another last byte: each prefix's bucket holds a hash, so the lookup searches a
        // bucket and doesn't find it, where an empty bucket answers before any search.
        var (path, active, exempt) = await BlockDays.CreateAsync(_directory);
        var absentActive = WithOtherLastByte(active[10]);
        var absentExempt = WithOtherLastByte(exempt[50]);
        active.ShouldNotContain(absentActive);
        exempt.ShouldNotContain(absentExempt);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Act
        var activeResult = lookup.Find([absentActive]);
        var exemptResult = lookup.Find([absentExempt]);

        // Assert
        activeResult.Value.ShouldBe(WhiteListFlatFileMatch.None);
        exemptResult.Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    private static WhiteListFlatFileHash WithOtherLastByte(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        bytes[WhiteListFlatFileHash.Size - 1] ^= 0x01;
        return StoreDays.Hash(bytes);
    }

    private Task<(string Path, List<WhiteListFlatFileHash> Active, List<WhiteListFlatFileHash> Exempt)> MinistryCopyAsync() => StoreDays.MinistryCopyAsync(_directory);

    private static BinaryDayLayout Layout(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(0, BinaryDayFormat.HeaderLength);
        BinaryDayHeader.TryRead(header, out var read).ShouldBeNull();
        return read.Layout;
    }

    private static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }

#if NET
    // The disk store's lookup (the store maps the day file and asks MappedDayLookup) allocates nothing per call: a binary search over the
    // mapped file's index, whatever the answer (performance.md).
    [Fact]
    public async Task Find_ActiveExemptAndMissingHashes_AllocatesNothing()
    {
        // Arrange
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var (path, active, exempt) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;
        WhiteListFlatFileHash[] activeHashes = [active[0]];
        WhiteListFlatFileHash[] exemptHashes = [exempt[0]];
        WhiteListFlatFileHash[] missingHashes = [default];

        // Act
        var allocated = ThreadAllocations.Measure(() =>
        {
            lookup.Find(activeHashes);
            lookup.Find(exemptHashes);
            lookup.Find(missingHashes);
        });

        // Assert
        allocated.ShouldBe(0, "a lookup allocates nothing per call: no result object, no enumerator, no span copy (performance.md)");
    }
#endif

    [Fact]
    public async Task Find_ByteChangedInABlockALookupReads_FailsOnlyTheLookupsThatReadIt()
    {
        // Arrange: a byte of active hash 10, in block 0.
        var (path, active, exempt) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 10);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;

        // Act
        var first = lookup.Find([active[10]]);
        var again = lookup.Find([active[10]]);
        var otherBlock = lookup.Find([active[150]]);
        var exemptList = lookup.Find([exempt[50]]);

        // Assert
        var error = first.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(BlockDays.BlockOffset(0));
        error.Message.ShouldContain("partially damaged");
        again.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(0));
        otherBlock.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        exemptList.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        damaged.ShouldBe([BlockDays.BlockOffset(0)]);
        lookup.IsVerified(0).ShouldBeFalse();
        lookup.IsVerified(2).ShouldBeTrue();
    }

    [Fact]
    public async Task Find_DamagedBlockNoLookupReads_AnswersEveryLookup()
    {
        // Arrange: a byte of active hash 100, in block 1, which none of the lookups reads: every hash but those of block 1, and but the
        // exempt hashes whose prefix has its active bucket in block 1 (a lookup searches the active list first).
        var (path, active, exempt) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 100);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;
        var blockOne = active.Skip(64).Take(64).Select(BlockDays.Prefix).ToHashSet();
        var activeProbes = active.Take(64).Concat(active.Skip(128)).ToArray();
        var exemptProbes = exempt.Where(hash => !blockOne.Contains(BlockDays.Prefix(hash))).ToArray();

        // Act
        var activeResults = activeProbes.Select(hash => lookup.Find([hash]).Value).ToList();
        var exemptResults = exemptProbes.Select(hash => lookup.Find([hash]).Value).ToList();

        // Assert
        activeResults.Count.ShouldBe(BlockDays.ActiveCount - 64);
        activeResults.ShouldAllBe(match => match == WhiteListFlatFileMatch.Active(0));
        exemptResults.Count.ShouldBeGreaterThan(BlockDays.ExemptCount / 2);
        exemptResults.ShouldAllBe(match => match == WhiteListFlatFileMatch.Exempt(0));
        damaged.ShouldBeEmpty();
        lookup.IsVerified(0).ShouldBeTrue();
        lookup.IsVerified(1).ShouldBeFalse();
        lookup.IsVerified(2).ShouldBeTrue();
    }

    [Fact]
    public async Task Find_EmptyBucketWhereADamagedBlockIs_ReturnsNone()
    {
        // Arrange: a hash of neither list whose prefix's bucket is empty and would start among the hashes of block 0, which is damaged.
        var (path, active, exempt) = await BlockDays.CreateAsync(_directory);
        var absent = BlockDays.AbsentInBlockZero(active, exempt);
        BlockDays.FlipActive(path, 5);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Act
        var result = lookup.Find([absent]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.None);
        lookup.IsVerified(0).ShouldBeFalse();
    }

    [Fact]
    public async Task Find_LastSlotOfTheExemptIndexEndingWhereTheTableStarts_ReadsOnlyThatSlot()
    {
        // Arrange: 64 hashes and no mask, so the exempt index ends on a block boundary where the table starts; a hash of the last
        // prefix reads the index's last slot, 4 bytes before the table, and no block past it.
        var faker = new Faker().WithConstantSeed();
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 40), FlatFileSamples.SortedHashes(faker, 24));
        var layout = Layout(day.CurrentPath);
        layout.TableOffset.ShouldBe(layout.ExemptIndexOffset + BinaryDayFormat.IndexLength);
        using var lookup = MappedDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay).Value;

        // Act
        var result = lookup.Find([WhiteListFlatFileHash.FromBytes(Enumerable.Repeat((byte)0xFF, WhiteListFlatFileHash.Size).ToArray())]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.None);
        lookup.IsVerified(layout.BlockCount - 1).ShouldBeTrue();
    }

    [Fact]
    public async Task Find_BucketAcrossABlockBoundary_ChecksBothBlocks()
    {
        // Arrange: active hashes 63 and 64 share their prefix, so their bucket ends in block 1; a byte of hash 100 (block 1) changes.
        var (path, active, _) = await BlockDays.CreateAsync(_directory, BlockDays.SharePrefixAcrossTheBoundary);
        using (var intact = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value)
        {
            intact.Find([active[63]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
            (intact.IsVerified(0), intact.IsVerified(1), intact.IsVerified(2)).ShouldBe((true, true, false));
        }

        BlockDays.FlipActive(path, 100);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Act
        var result = lookup.Find([active[63]]);

        // Assert: block 0 matched, block 1 didn't.
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(1));
        lookup.IsVerified(0).ShouldBeTrue();
        lookup.IsVerified(1).ShouldBeFalse();
    }

    [Fact]
    public async Task Find_BucketAcrossABlockBoundaryWithItsFirstBlockVerified_ChecksTheSecond()
    {
        // Arrange: active hashes 63 and 64 share their prefix, so their bucket ends in block 1, which is damaged (a byte of hash 100);
        // a lookup of hash 0 verifies block 0 first, so only the second block of the bucket is left to check (#547's fast path).
        var (path, active, _) = await BlockDays.CreateAsync(_directory, BlockDays.SharePrefixAcrossTheBoundary);
        BlockDays.FlipActive(path, 100);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        lookup.Find([active[0]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (lookup.IsVerified(0), lookup.IsVerified(1)).ShouldBe((true, false));

        // Act
        var result = lookup.Find([active[63]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(1));
        lookup.IsVerified(1).ShouldBeFalse();
    }

    [Fact]
    public async Task Find_DamagedBlockBetweenVerifiedOnesOfOneWord_KeepsEveryBit()
    {
        // Arrange: blocks 0, 1 and 2 share a 64-bit word of each bitmap; block 1 is damaged.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 70);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;
        lookup.Find([active[0]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));

        // Act
        var inDamaged = lookup.Find([active[70]]);
        var inDamagedAgain = lookup.Find([active[80]]);
        var after = lookup.Find([active[150]]);

        // Assert
        inDamaged.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(1));
        inDamagedAgain.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(1));
        after.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (lookup.IsVerified(0), lookup.IsVerified(1), lookup.IsVerified(2)).ShouldBe((true, false, true));
        damaged.ShouldBe([BlockDays.BlockOffset(1)]);
    }

    [Fact]
    public async Task Find_ConcurrentFirstLookupsOfTheSameBlocks_AllAnswerAndReportTheDamageOnce()
    {
        // Arrange: block 1 is damaged; eight threads of their own, released together, look up hashes of blocks 0, 1 and 2 of a fresh
        // mapping, in a different order each.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 90);
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = 0;
        lookup.OnBlockDamaged = _ => Interlocked.Increment(ref damaged);
        int[] probes = [3, 70, 130, 4, 71, 131];
        // Act
        var results = await BlockDays.LookUpConcurrentlyAsync(lookup, active, probes);

        // Assert
        results.Count.ShouldBe(BlockDays.ThreadCount * probes.Length);
        foreach (var (probe, outcome) in results)
            outcome.ShouldBe(probe / 64 == 1 ? DayCorruptions.BlockDamaged : DayCorruptions.Valid, "probe " + probe);
        damaged.ShouldBe(1);
        (lookup.IsVerified(0), lookup.IsVerified(1), lookup.IsVerified(2)).ShouldBe((true, false, true));
    }
}
