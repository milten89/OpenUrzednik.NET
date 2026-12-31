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
}
