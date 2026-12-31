using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Theory]
    [InlineData(WhiteListFlatFileDamagedDay.Keep, false)]
    [InlineData(WhiteListFlatFileDamagedDay.Remove, true)]
    [InlineData(WhiteListFlatFileDamagedDay.Quarantine, true)]
    public void RefusesDamagedDays_DamagedDayOption_IsTrueUnlessTheStoreKeepsDamagedDays(WhiteListFlatFileDamagedDay damagedDay, bool refuses)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        using var store = CreateDiskStore(directory, damagedDay);

        // Assert
        store.RefusesDamagedDays.ShouldBe(refuses);
        store.Days.RefusesDamagedDays.ShouldBe(refuses);
    }
}
