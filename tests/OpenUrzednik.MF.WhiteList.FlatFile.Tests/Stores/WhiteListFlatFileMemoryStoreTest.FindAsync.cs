using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileMemoryStoreTest
{
    [Fact]
    public async Task FindAsync_DayWithDamagedBlocks_FailsTheLookupsOfTheirHashesAndAnswersTheRest()
    {
        // Arrange: a day the refresher imports from a damaged archive (#553), which only the built-in stores get (DamagedDayLookups).
        var (day, active, exempt) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        Disposables.Add(day);
        var store = await StoreWithAsync(day);

        // Act & Assert
        await DamagedDayLookups.ShouldFailOnlyTheDamagedBlocksAsync(store, SyntheticDay, active, exempt);
    }

    [Fact]
    public async Task FindAsync_SameAnswerTwice_ReturnsTheSameCompletedTask()
    {
        // Arrange: the usual answers share their completed tasks (#547).
        var hashes = Hashes(NewFaker(), 3);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], [hashes[1]]));
        var active = new[] { StoreDays.Hash(hashes[0]) };
        var missing = new[] { StoreDays.Hash(hashes[2]) };

        // Act
        var found = store.FindAsync(SyntheticDay, active, Token);
        var foundAgain = store.FindAsync(SyntheticDay, active, Token);
        var none = store.FindAsync(SyntheticDay, missing, Token);
        var noneAgain = store.FindAsync(SyntheticDay, missing, Token);

        // Assert
        foundAgain.ShouldBeSameAs(found);
        noneAgain.ShouldBeSameAs(none);
        (await found).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await none).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

#if NET
    [Fact]
    public async Task FindAsync_UsualAnswers_AllocatesNothing()
    {
        // Arrange: a match of the first candidates or none completes in the day's shared tasks (#547); each answer is warmed up first.
        Assert.SkipWhen(OpenUrzednik.TestCommon.ThreadAllocations.UnderStryker, OpenUrzednik.TestCommon.ThreadAllocations.SkippedUnderStryker);
        var hashes = Hashes(NewFaker(), 3);
        var store = await StoreWithAsync(await SyntheticAsync([hashes[0]], [hashes[1]]));
        WhiteListFlatFileHash[] activeHashes = [StoreDays.Hash(hashes[0])];
        WhiteListFlatFileHash[] exemptHashes = [StoreDays.Hash(hashes[1])];
        WhiteListFlatFileHash[] missingHashes = [StoreDays.Hash(hashes[2])];
        (await store.FindAsync(SyntheticDay, activeHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
        (await store.FindAsync(SyntheticDay, exemptHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.Exempt(0));
        (await store.FindAsync(SyntheticDay, missingHashes, Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);

        // Act
        var allocated = OpenUrzednik.TestCommon.ThreadAllocations.Measure(() =>
        {
            _ = store.FindAsync(SyntheticDay, activeHashes, Token);
            _ = store.FindAsync(SyntheticDay, exemptHashes, Token);
            _ = store.FindAsync(SyntheticDay, missingHashes, Token);
        });

        // Assert
        allocated.ShouldBe(0, "a lookup allocates no task for the usual answers (#547)");
    }
#endif
}
