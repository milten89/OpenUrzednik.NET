using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class RandomAccessDayLookupTest
{
    [Fact]
    public async Task Find_IndexesFitTheirLists_FindsBothLists()
    {
        // Arrange
        var (lookup, _, active, exempt) = await OpenMinistryAsync();
        using var owned = lookup;

        // Act
        var activeMatch = lookup.Find([active[active.Count - 1]]);
        var exemptMatch = lookup.Find([exempt[exempt.Count - 1]]);

        // Assert
        activeMatch.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        exemptMatch.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

    [Fact]
    public async Task Find_CandidatesInOrder_ReturnsTheLowestThatMatches()
    {
        // Arrange
        var (lookup, _, active, exempt) = await OpenMinistryAsync();
        using var owned = lookup;
        var absent = StoreDays.Hash(HashOf((0, 0x7F), (63, 9)));

        // Act
        var match = lookup.Find([absent, exempt[0], active[0]]);

        // Assert
        match.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(1));
        lookup.Find([absent]).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task Find_DayWithBucketsOfManyHashes_AnswersLikeTheMappedDay()
    {
        // Arrange: hashes on the first and the last prefix, several in one bucket (one prefix, one key, differing in the last byte) and
        // buckets of no hash; probes of stored hashes, their neighbours and others.
        var faker = new Faker().WithConstantSeed();
        var spread = SortedHashes(faker, 300);
        byte[][] active =
        [
            HashOf((1, 0x00), (63, 1)),
            HashOf((1, 0x00), (63, 2)),
            HashOf((1, 0x00), (62, 1)),
            HashOf((0, 0x12), (1, 0x34), (2, 0x56)),
            HashOf((0, 0x12), (1, 0x34), (2, 0x57)),
            HashOf((0, 0xFF), (1, 0xFF), (63, 1)),
            HashOf((0, 0xFF), (1, 0xFF), (63, 2)),
            .. spread.Where((_, index) => index % 2 == 0),
        ];
        byte[][] exempt = [HashOf((0, 0xFF), (1, 0xFF), (63, 3)), HashOf((0, 0x12), (1, 0x34), (2, 0x56)), .. spread.Where((_, index) => index % 7 == 0)];
        using var day = await StoreDays.SyntheticAsync(_directory, active, exempt);
        using var mapped = MappedDayLookup.Open(day.CurrentPath, SampleDay).Value;
        using var lookup = RandomAccessDayLookup.Open(day.CurrentPath, SampleDay).Value;
        var probes = active.Concat(exempt).Concat(spread).SelectMany(hash => new[] { hash, Neighbour(hash, 1), Neighbour(hash, -1) }).Distinct(new BytesComparer());

        // Act & Assert
        var checkedProbes = 0;
        foreach (var probe in probes)
        {
            var hash = StoreDays.Hash(probe);
            lookup.Find([hash]).Value.ShouldBe(mapped.Find([hash]).Value);
            checkedProbes++;
        }

        checkedProbes.ShouldBeGreaterThan(900);
        lookup.Find([StoreDays.Hash(HashOf((0, 0xFF), (1, 0xFF), (63, 1)))]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        lookup.Find([StoreDays.Hash(HashOf((0, 0xFF), (1, 0xFF), (63, 3)))]).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
    }

    [Fact]
    public async Task Find_ActiveIndexPastTheList_ReturnsHeaderInvalid()
    {
        // Arrange: every slot past the list's end, in the index that opening reads, with the checksums written anew.
        var (path, active, _) = await StoreDays.MinistryCopyAsync(_directory);
        BlockDays.Overwrite(path, BlockDays.Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
        BlockDays.RewriteChecksums(path);
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task Find_ExemptBucketReversed_ReturnsHeaderInvalid()
    {
        // Arrange: the exempt hash's slot ends its bucket before it starts, with the checksums written anew.
        var (path, _, exempt) = await StoreDays.MinistryCopyAsync(_directory);
        var bytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(bytes);
        var slot = DayCorruptions.Prefix(bytes);
        BlockDays.Overwrite(path, BlockDays.Layout(path).ExemptIndexOffset + (slot * 4L), [2, 0, 0, 0, 1, 0, 0, 0]);
        BlockDays.RewriteChecksums(path);
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([exempt[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    public async Task Find_IndexChangedOnDiskAfterOpening_AnswersFromTheIndexInMemory()
    {
        // Arrange: the index was read, with its checks, when the day was opened; the active list's first blocks are none of its blocks.
        // Windows doesn't let another handle write to a file the lookup holds open.
        Assert.SkipWhen(MappedFiles.RefusesWriters, "Windows doesn't let a file change while a handle without write sharing is open.");
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        BlockDays.Overwrite(path, BlockDays.Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task Find_Bucket_RentsOneBufferForItsBlocksAndTheirEntriesThenOneForTheBucket()
    {
        // Arrange: active hash 0 starts block 0 and its bucket (the hashes of its prefix) lies inside it.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var pool = new CountingPool();
        lookup.Buffers = pool;
        var bucketLength = active.Count(hash => BlockDays.Prefix(hash) == BlockDays.Prefix(active[0])) * WhiteListFlatFileHash.Size;

        // Act
        var first = lookup.Find([active[0]]);
        var firstRequest = pool.LargestRequest;
        var again = lookup.Find([active[0]]);

        // Assert: the first lookup reads block 0 whole and its table entry; the second finds the block checked and reads the bucket.
        (first.Value, again.Value).ShouldBe((WhiteListFlatFileMatch.Active(0), WhiteListFlatFileMatch.Active(0)));
        (pool.Rented, pool.Returned).ShouldBe((2, 2));
        firstRequest.ShouldBe(BinaryDayFormat.BlockSize + BinaryDayFormat.BlockChecksumLength);
        pool.LargestRequest.ShouldBe(firstRequest);
        pool.LastRequest.ShouldBe(bucketLength);
        lookup.IsVerified(0).ShouldBeTrue();
    }

    [Fact]
    public async Task Find_EmptyBucket_ReadsNothing()
    {
        // Arrange: a prefix no stored hash has.
        var (lookup, _, _, _) = await OpenMinistryAsync();
        using var owned = lookup;
        var pool = new CountingPool();
        lookup.Buffers = pool;

        // Act
        var match = lookup.Find([StoreDays.Hash(HashOf((0, 0x7F), (1, 0x7F), (63, 9)))]);

        // Assert
        match.Value.ShouldBe(WhiteListFlatFileMatch.None);
        pool.Rented.ShouldBe(0);
    }

    [Fact]
    public async Task Find_DamagedIndex_ReadsNothing()
    {
        // Arrange
        var (path, active, _) = await StoreDays.MinistryCopyAsync(_directory);
        BlockDays.Overwrite(path, BlockDays.Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
        BlockDays.RewriteChecksums(path);
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;
        var pool = new CountingPool();
        lookup.Buffers = pool;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.IsFailure.ShouldBeTrue();
        pool.Rented.ShouldBe(0);
    }

    [Fact]
    public async Task Find_FileTruncatedAfterOpening_ThrowsEndOfStreamExceptionAndReturnsTheBuffer()
    {
        // Arrange: Windows doesn't let another handle write to a file the lookup holds open, so the file can't shrink there.
        Assert.SkipWhen(MappedFiles.RefusesWriters, "Windows doesn't let a file shrink while a handle without write sharing is open.");
        var (lookup, path, active, _) = await OpenMinistryAsync();
        using var owned = lookup;
        var pool = new CountingPool();
        lookup.Buffers = pool;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            file.SetLength(BinaryDayFormat.HeaderLength);

        // Act & Assert
        Should.Throw<EndOfStreamException>(() => lookup.Find([active[0]]));
        (pool.Rented, pool.Returned).ShouldBe((1, 1));
    }

    [Fact]
    public async Task Find_ByteChangedInABlockALookupReads_FailsOnlyTheLookupsThatReadIt()
    {
        // Arrange: a byte of active hash 10, in block 0.
        var (path, active, exempt) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 10);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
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
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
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
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Act
        var result = lookup.Find([absent]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.None);
        lookup.IsVerified(0).ShouldBeFalse();
    }

    [Fact]
    public async Task Find_LastSlotOfTheExemptIndexEndingWhereTheTableStarts_AnswersFromTheLastSlot()
    {
        // Arrange: 64 hashes and no mask, so the exempt index ends on a block boundary where the table starts; the exempt list holds a
        // hash of the last prefix, whose bucket ends at the list's end.
        var faker = new Faker().WithConstantSeed();
        var exempt = FlatFileSamples.SortedHashes(faker, 23);
        var lastPrefix = FlatFileSamples.HashOf((0, 0xFF), (1, 0xFF), (63, 1));
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 40), [.. exempt, lastPrefix]);
        var layout = BlockDays.Layout(day.CurrentPath);
        layout.TableOffset.ShouldBe(layout.ExemptIndexOffset + BinaryDayFormat.IndexLength);
        using var lookup = RandomAccessDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay).Value;

        // Act
        var found = lookup.Find([StoreDays.Hash(lastPrefix)]);
        var missing = lookup.Find([StoreDays.Hash(FlatFileSamples.HashOf((0, 0xFF), (1, 0xFF), (63, 2)))]);

        // Assert
        found.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        missing.Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task Find_LastSlotOfAnIndexBeforeADamagedBlock_AnswersFromTheLastSlotOnly()
    {
        // Arrange: 64 hashes, so the active index ends on a block boundary where the exempt index starts; that block is damaged. The
        // last slot of the active index is its last entry alone (there is no entry after it to read), so the damage doesn't touch it.
        var faker = new Faker().WithConstantSeed();
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 40), FlatFileSamples.SortedHashes(faker, 24));
        var layout = BlockDays.Layout(day.CurrentPath);
        (layout.ExemptIndexOffset % BinaryDayFormat.BlockSize).ShouldBe(0);
        var good = await File.ReadAllBytesAsync(day.CurrentPath, TestContext.Current.CancellationToken);
        BlockDays.Overwrite(day.CurrentPath, layout.ExemptIndexOffset + 10, [(byte)(good[layout.ExemptIndexOffset + 10] ^ 0x01)]);
        using var lookup = RandomAccessDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;

        // Act
        var lastPrefix = lookup.Find([StoreDays.Hash(HashWithPrefix(0xFFFF))]);
        var firstPrefix = lookup.Find([StoreDays.Hash(HashWithPrefix(0))]);

        // Assert: the last prefix is looked up in the active list's last slot, then in the exempt list's, whose block is intact; the
        // first prefix's exempt slot lies in the damaged block.
        lastPrefix.Value.ShouldBe(WhiteListFlatFileMatch.None);
        firstPrefix.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(layout.ExemptIndexOffset);
        damaged.ShouldBe([layout.ExemptIndexOffset]);
    }

    [Theory]
    [InlineData(4103, false)]
    [InlineData(4104, true)]
    public async Task Find_BucketNeedingMoreThanTheLimit_ReturnsAnIndexThatDoesntFitTheList(long limit, bool answers)
    {
        // Arrange: the first lookup of a bucket in block 0 reads the block and its entry: 4,096 + 8 bytes.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var pool = new CountingPool();
        lookup.Buffers = pool;
        lookup.MaxReadLength = limit;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        if (answers)
        {
            result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
            pool.Rented.ShouldBe(1);
        }
        else
        {
            result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
            pool.Rented.ShouldBe(0);
            lookup.IsVerified(0).ShouldBeFalse();
        }
    }

    [Fact]
    public async Task Find_BucketOfCheckedBlocksLongerThanTheLimit_ReturnsAnIndexThatDoesntFitTheList()
    {
        // Arrange: block 0 checked, then a limit under the bucket's own length (the hashes of active hash 5's prefix).
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        lookup.Find([active[0]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        lookup.MaxReadLength = WhiteListFlatFileHash.Size - 1;

        // Act
        var result = lookup.Find([active[5]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task Find_BucketAcrossABlockBoundary_ChecksBothBlocks()
    {
        // Arrange: active hashes 63 and 64 share their prefix, so their bucket ends in block 1; a byte of hash 100 (block 1) changes.
        var (path, active, _) = await BlockDays.CreateAsync(_directory, BlockDays.SharePrefixAcrossTheBoundary);
        using (var intact = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value)
        {
            var pool = new CountingPool();
            intact.Buffers = pool;
            intact.Find([active[63]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
            (intact.IsVerified(0), intact.IsVerified(1), intact.IsVerified(2)).ShouldBe((true, true, false));
            pool.LastRequest.ShouldBe(2 * (BinaryDayFormat.BlockSize + BinaryDayFormat.BlockChecksumLength));
        }

        BlockDays.FlipActive(path, 100);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Act
        var result = lookup.Find([active[63]]);

        // Assert: block 0 matched, block 1 didn't.
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(1));
        lookup.IsVerified(0).ShouldBeTrue();
        lookup.IsVerified(1).ShouldBeFalse();
    }

    [Fact]
    public async Task Find_BucketInALaterBlock_ReadsAndChecksThatBlockOnly()
    {
        // Arrange: active hash 100 lies in block 1.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var pool = new CountingPool();
        lookup.Buffers = pool;

        // Act
        var result = lookup.Find([active[100]]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        pool.LastRequest.ShouldBe(BinaryDayFormat.BlockSize + BinaryDayFormat.BlockChecksumLength);
        (lookup.IsVerified(0), lookup.IsVerified(1), lookup.IsVerified(2)).ShouldBe((false, true, false));
    }

    [Fact]
    public async Task Find_BucketOfCheckedBlocks_ReadsOnlyTheBucket()
    {
        // Arrange: block 0 checked by a lookup of active hash 0, then another hash of the block.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        lookup.Find([active[0]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        var pool = new CountingPool();
        lookup.Buffers = pool;

        // Act
        var result = lookup.Find([active[5]]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (pool.Rented, pool.Returned).ShouldBe((1, 1));
        pool.LastRequest.ShouldBe(active.Count(hash => BlockDays.Prefix(hash) == BlockDays.Prefix(active[5])) * WhiteListFlatFileHash.Size);
    }

    [Fact]
    public async Task Find_DamagedBlockBetweenVerifiedOnesOfOneWord_KeepsEveryBit()
    {
        // Arrange: blocks 0, 1 and 2 share a 64-bit word of each bitmap; block 1 is damaged.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 70);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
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
        // opening, in a different order each.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        BlockDays.FlipActive(path, 90);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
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

    [Fact]
    public async Task Find_IndexBlockDamagedAtOpening_FailsOnlyTheLookupsWhoseSlotLiesInIt()
    {
        // Arrange: the active index starts in block 4 at byte 3,200 of it (300 hashes before it), so block 5 holds its entries 320 to 1,343.
        // A byte of entry 700 changes. The slot of prefix 319 reads entries 319 and 320, across the boundary of blocks 4 and 5.
        var (path, active, _) = await BlockDays.CreateAsync(_directory);
        var good = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var damagedByte = BlockDays.Layout(path).ActiveIndexOffset + (700 * sizeof(uint));
        BlockDays.Overwrite(path, damagedByte, [(byte)(good[damagedByte] ^ 0x01)]);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;

        // Act
        var inside = lookup.Find([StoreDays.Hash(HashWithPrefix(700))]);
        var insideAgain = lookup.Find([StoreDays.Hash(HashWithPrefix(701))]);
        var across = lookup.Find([StoreDays.Hash(HashWithPrefix(319))]);
        var before = lookup.Find([StoreDays.Hash(HashWithPrefix(318))]);
        var after = lookup.Find([StoreDays.Hash(HashWithPrefix(1500))]);
        var other = lookup.Find([active[10]]);

        // Assert: the lookups of prefixes 700, 701 and 319 fail; the store hears of block 5 once.
        foreach (var failed in new[] { inside, insideAgain, across })
            failed.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockDays.BlockOffset(5));
        before.Value.ShouldBe(WhiteListFlatFileMatch.None);
        after.Value.ShouldBe(WhiteListFlatFileMatch.None);
        other.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        damaged.ShouldBe([BlockDays.BlockOffset(5)]);
    }

    [Fact]
    public async Task Find_ExemptIndexBlockDamagedAtOpening_FailsTheLookupAfterTheActiveListMissed()
    {
        // Arrange: a byte of the exempt index's entry 700; a hash of that prefix that the active list doesn't hold.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var good = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var layout = BlockDays.Layout(path);
        var damagedByte = layout.ExemptIndexOffset + (700 * sizeof(uint));
        BlockDays.Overwrite(path, damagedByte, [(byte)(good[damagedByte] ^ 0x01)]);
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;
        var damaged = new List<long>();
        lookup.OnBlockDamaged = damaged.Add;

        // Act
        var result = lookup.Find([StoreDays.Hash(HashWithPrefix(700))]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(DayCorruptions.BlockOf(damagedByte));
        damaged.ShouldBe([DayCorruptions.BlockOf(damagedByte)]);
    }

    // A hash of no list whose first two bytes are the prefix.
    private static byte[] HashWithPrefix(int prefix)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        bytes[0] = (byte)(prefix >> 8);
        bytes[1] = (byte)prefix;
        return bytes;
    }

    [Fact]
    public async Task Find_LookupsOnManyThreads_AllAnswerRight()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 400);
        using var day = await StoreDays.SyntheticAsync(_directory, hashes.Where((_, index) => index % 2 == 0).ToArray(), []);
        using var lookup = RandomAccessDayLookup.Open(day.CurrentPath, SampleDay).Value;

        // Act
        var wrong = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = TestContext.Current.CancellationToken }, worker =>
        {
            for (var round = 0; round < 5; round++)
            {
                for (var i = 0; i < hashes.Length; i++)
                {
                    var expected = i % 2 == 0 ? WhiteListFlatFileMatch.Active(0) : WhiteListFlatFileMatch.None;
                    if (lookup.Find([StoreDays.Hash(hashes[i])]).Value != expected)
                        wrong.Add(i);
                }
            }
        });

        // Assert
        wrong.ShouldBeEmpty();
    }

    private sealed class BytesComparer : IEqualityComparer<byte[]>
    {
        public bool Equals(byte[]? x, byte[]? y) => x!.AsSpan().SequenceEqual(y);

        public int GetHashCode(byte[] obj) => BitConverter.ToInt32(obj, 0) ^ BitConverter.ToInt32(obj, 60);
    }
}
