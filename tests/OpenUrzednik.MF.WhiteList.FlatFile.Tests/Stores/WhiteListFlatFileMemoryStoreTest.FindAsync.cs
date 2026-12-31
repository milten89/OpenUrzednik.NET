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
}
