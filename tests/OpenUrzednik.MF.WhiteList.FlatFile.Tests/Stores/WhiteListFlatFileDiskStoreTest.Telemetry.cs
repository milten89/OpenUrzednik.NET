using NSubstitute;

using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The disk store's one log event: a damaged stored file, with the day, the error code and the handling, never a hash.
public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Keep)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine)]
    public async Task FindAsync_DamagedFile_LogsStoredDayDamagedOnce(WhiteListFlatFileDamagedDay damagedDay)
    {
        // Arrange
        var (active, _) = await MinistryHashesAsync();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, _, _) = await DamagedStoreAsync(damagedDay, logger);

        // Act
        var result = await store.FindAsync(MinistryDay, [active[0]], Token);
        await store.FindAsync(MinistryDay, [active[0]], Token);

        // Assert
        ShouldBeDamaged(result);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store is damaged: {code}; handled by {damagedDay}",
            "date", "2019-11-21", "code", result.Errors[0].Code, "damagedDay", damagedDay);
        logger.ReceivedCalls().Count().ShouldBe(1);
    }
}
