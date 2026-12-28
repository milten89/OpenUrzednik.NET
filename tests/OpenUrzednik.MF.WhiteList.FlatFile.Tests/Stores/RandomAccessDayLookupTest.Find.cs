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
        // Arrange: every slot past the list's end, in the index that opening reads.
        var (path, active, _) = await StoreDays.MinistryCopyAsync(_directory);
        Overwrite(path, Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("activeIndex");
    }

    [Fact]
    public async Task Find_ExemptBucketReversed_ReturnsHeaderInvalid()
    {
        // Arrange: the exempt hash's slot ends its bucket before it starts.
        var (path, _, exempt) = await StoreDays.MinistryCopyAsync(_directory);
        var bytes = new byte[WhiteListFlatFileHash.Size];
        exempt[0].CopyTo(bytes);
        var slot = DayCorruptions.Prefix(bytes);
        Overwrite(path, Layout(path).ExemptIndexOffset + (slot * 4L), [2, 0, 0, 0, 1, 0, 0, 0]);
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        var result = lookup.Find([exempt[0]]);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("exemptIndex");
    }

    [Fact]
    public async Task Find_IndexChangedOnDiskAfterOpening_AnswersFromTheIndexInMemory()
    {
        // Arrange: the index was read when the day was opened. Windows doesn't let another handle write to a file the lookup holds open.
        Assert.SkipWhen(MappedFiles.RefusesWriters, "Windows doesn't let a file change while a handle without write sharing is open.");
        var (path, active, _) = await StoreDays.MinistryCopyAsync(_directory);
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;
        Overwrite(path, Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());

        // Act
        var result = lookup.Find([active[0]]);

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task Find_Bucket_RentsOneBufferForItAndReturnsIt()
    {
        // Arrange
        var (lookup, _, active, _) = await OpenMinistryAsync();
        using var owned = lookup;
        var pool = new CountingPool();
        lookup.Buffers = pool;
        var bytes = new byte[WhiteListFlatFileHash.Size];
        active[0].CopyTo(bytes);
        var bucketHashes = active.Count(hash => Prefix(hash) == DayCorruptions.Prefix(bytes));

        // Act
        var match = lookup.Find([active[0]]);

        // Assert: one bucket of the active list, and no read of the exempt list (the hash was found before it).
        match.Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (pool.Rented, pool.Returned).ShouldBe((1, 1));
        pool.LargestRequest.ShouldBe(bucketHashes * WhiteListFlatFileHash.Size);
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
        Overwrite(path, Layout(path).ActiveIndexOffset, Enumerable.Repeat((byte)0xFF, BinaryDayFormat.IndexLength).ToArray());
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

    private static int Prefix(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return DayCorruptions.Prefix(bytes);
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
