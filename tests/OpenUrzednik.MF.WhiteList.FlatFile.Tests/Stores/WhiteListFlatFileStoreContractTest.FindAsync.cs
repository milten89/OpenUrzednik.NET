using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public abstract partial class WhiteListFlatFileStoreContractTest
{
    // The outcome of a lookup of one hash in the synthetic day: active, exempt, none, or damaged with the block's offset.
    private static async Task<string> OutcomeAsync(IWhiteListFlatFileStore store, WhiteListFlatFileHash hash)
    {
        var result = await store.FindAsync(SyntheticDay, [hash], Token);
        if (result.IsFailure)
            return Invariant($"damaged {result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset}");
        if (result.Value == WhiteListFlatFileMatch.None)
            return "none";
        return result.Value == WhiteListFlatFileMatch.Active(0) ? "active" : "exempt";
    }

    [Fact]
    public async Task FindAsync_DayWithDamagedBlocks_FailsTheLookupsOfTheirHashesAndAnswersTheRest()
    {
        // Arrange: a day the refresher imports from a damaged archive (#553); block 1 holds active hashes 64 to 127, block 4 exempt
        // hashes 56 to 99 and the start of the active index (BlockDays), so the disk store also fails a lookup of a hash with a low
        // prefix, which reads that part of the index; the hashes looked up here have higher prefixes.
        var (day, active, exempt) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        Disposables.Add(day);
        var store = await StoreWithAsync(day);

        // Act & Assert
        (await OutcomeAsync(store, active[0])).ShouldBe("active");
        (await OutcomeAsync(store, active[199])).ShouldBe("active");
        (await OutcomeAsync(store, exempt[20])).ShouldBe("exempt");
        (await OutcomeAsync(store, active[64])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(1)}"));
        (await OutcomeAsync(store, active[127])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(1)}"));
        (await OutcomeAsync(store, exempt[99])).ShouldBe(Invariant($"damaged {BlockDays.BlockOffset(4)}"));
        var info = (await store.GetDayAsync(SyntheticDay, Token)).Value;
        info.ActiveCount.ShouldBe(BlockDays.ActiveCount);
        info.ExemptCount.ShouldBe(BlockDays.ExemptCount);
    }

    [Fact]
    public async Task FindAsync_SeveralCandidates_ReturnsTheLowestThatMatches()
    {
        // Arrange
        var hashes = Hashes(NewFaker(), 4);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], [hashes[1]]));

        // Act
        var match = await FindAsync(store, SyntheticDay, hashes[2], hashes[1], hashes[0]);

        // Assert
        match.ShouldBe(WhiteListFlatFileMatch.Exempt(1));
    }

    [Fact]
    public async Task FindAsync_CandidateInBothLists_ReturnsActive()
    {
        // Arrange
        var hashes = Hashes(NewFaker(), 2);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], [hashes[0], hashes[1]]));

        // Act
        var match = await FindAsync(store, SyntheticDay, hashes[1], hashes[0]);

        // Assert: the first candidate is only exempt, so it wins over the second.
        match.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await FindAsync(store, SyntheticDay, hashes[0])).ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Fact]
    public async Task FindAsync_NoCandidateMatches_ReturnsNone()
    {
        // Arrange
        var hashes = Hashes(NewFaker(), 4);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], [hashes[1]]));

        // Act
        var match = await FindAsync(store, SyntheticDay, hashes[2], hashes[3]);

        // Assert
        match.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task FindAsync_ManyHashes_FindsEachAndNoNeighbour()
    {
        // Arrange: hashes spread over the prefixes, so buckets hold several and some prefixes none.
        var hashes = Hashes(NewFaker(), 600);
        var stored = hashes.Where((_, index) => index % 2 == 0).ToArray();
        var store = await StoreWithAsync(await SyntheticAsync(stored, []));

        // Act
        var matches = new List<WhiteListFlatFileMatch>();
        foreach (var hash in hashes)
            matches.Add(await FindAsync(store, SyntheticDay, hash));

        // Assert
        matches.ShouldBe(hashes.Select((_, index) => index % 2 == 0 ? WhiteListFlatFileMatch.Active(0) : WhiteListFlatFileMatch.None).ToList());
    }

    [Fact]
    public async Task FindAsync_ManyHashesWithOnePrefix_FindsEachAndNoNeighbour()
    {
        // Arrange: one bucket of many hashes (the disk store searches a prefix's bucket), every other one stored, and a miss below all.
        var faker = NewFaker();
        var hashes = Enumerable.Range(0, 64).Select(_ =>
        {
            var hash = faker.Random.Bytes(WhiteListFlatFileHash.Size);
            hash[0] = 0x5A;
            hash[1] = 0x5A;
            return hash;
        }).OrderBy(hash => BitConverter.ToString(hash), StringComparer.Ordinal).ToArray();
        var stored = hashes.Where((_, index) => index % 2 == 0).ToArray();
        var store = await StoreWithAsync(await SyntheticAsync(stored, []));

        // Act
        var matches = new List<WhiteListFlatFileMatch>();
        foreach (var hash in hashes)
            matches.Add(await FindAsync(store, SyntheticDay, hash));

        // Assert
        matches.ShouldBe(hashes.Select((_, index) => index % 2 == 0 ? WhiteListFlatFileMatch.Active(0) : WhiteListFlatFileMatch.None).ToList());
        (await FindAsync(store, SyntheticDay, FlatFileSamples.HashOf((0, 0x5A), (1, 0x5A)))).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Fact]
    public async Task FindAsync_FirstAndLastPrefix_FindsBoth()
    {
        // Arrange
        var low = FlatFileSamples.HashOf((63, 1));
        var high = FlatFileSamples.HashOf((0, 0xFF), (1, 0xFF), (63, 1));
        var highest = Enumerable.Repeat((byte)0xFF, WhiteListFlatFileHash.Size).ToArray();
        var store = await StoreWithAsync(await SyntheticAsync([low, high], [highest]));

        // Act & Assert
        (await FindAsync(store, SyntheticDay, low)).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, high)).ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await FindAsync(store, SyntheticDay, highest)).ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await FindAsync(store, SyntheticDay, FlatFileSamples.HashOf())).ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Theory]
    [InlineData(InterpolationLayouts.EvenlySpread)]
    [InlineData(InterpolationLayouts.Skewed)]
    [InlineData(InterpolationLayouts.EqualKeys)]
    [InlineData(InterpolationLayouts.TinyBuckets)]
    [InlineData(InterpolationLayouts.FirstAndLastBucket)]
    public async Task FindAsync_Layout_FindsEachHashAndNeitherNeighbourNorBucketEdge(string layout)
    {
        // Arrange: the layout's hashes alternate between the lists; every one, its neighbours one above and one below (as 512-bit numbers,
        // so they sort right next to it) and the edges of the buckets are asked for, and a plain set of each list says what to find.
        var hashes = InterpolationLayouts.Hashes(layout);
        var active = hashes.Where((_, index) => index % 2 == 0).ToArray();
        var exempt = hashes.Where((_, index) => index % 2 == 1).ToArray();
        var store = await StoreWithAsync(await SyntheticAsync(active, exempt));
        var activeSet = new HashSet<WhiteListFlatFileHash>(active.Select(StoreDays.Hash));
        var exemptSet = new HashSet<WhiteListFlatFileHash>(exempt.Select(StoreDays.Hash));
        var probes = hashes.SelectMany(hash => new[] { hash, Neighbour(hash, -1), Neighbour(hash, 1) }).Concat(InterpolationLayouts.Absent(layout)).ToArray();

        // Act
        var actual = new List<WhiteListFlatFileMatch>();
        foreach (var probe in probes)
            actual.Add(await FindAsync(store, SyntheticDay, probe));

        // Assert
        actual.ShouldBe(probes.Select(probe =>
        {
            var hash = StoreDays.Hash(probe);
            return activeSet.Contains(hash) ? WhiteListFlatFileMatch.Active(0) : exemptSet.Contains(hash) ? WhiteListFlatFileMatch.Exempt(0) : WhiteListFlatFileMatch.None;
        }).ToList());
    }

    [Fact]
    public async Task FindAsync_MissingDay_ReturnsDayNotFound()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act
        var result = await store.FindAsync(SyntheticDay, [StoreDays.Hash(FlatFileSamples.HashOf())], Token);

        // Assert
        ShouldBeDayNotFound(result, SyntheticDay);
    }

    [Fact]
    public void FindAsync_NullHashes_ThrowsSynchronously()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = store.FindAsync(MinistryDay, null!, Token); }).ParamName.ShouldBe("hashes");
    }

    [Fact]
    public void FindAsync_EmptyHashes_ThrowsSynchronously()
    {
        // Arrange
        var store = CreateStore();

        // Act & Assert
        Should.Throw<ArgumentException>(() => { _ = store.FindAsync(MinistryDay, [], Token); }).ParamName.ShouldBe("hashes");
    }

    [Fact]
    public async Task FindAsync_Cancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var store = await StoreWithAsync(await MinistryAsync());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => store.FindAsync(MinistryDay, [StoreDays.Hash(FlatFileSamples.HashOf())], Cancelled()));
    }
}
