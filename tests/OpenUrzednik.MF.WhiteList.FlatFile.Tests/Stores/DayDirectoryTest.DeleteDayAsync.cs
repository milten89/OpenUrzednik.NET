using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public async Task DeleteDayAsync_DayStored_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();
        WriteShortDayFile();

        // Act
        var result = await days.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        File.Exists(MinistryPath).ShouldBeFalse();
        ShouldHaveReleasedTheWriteLock(days);
    }

    [Fact]
    public async Task DeleteDayAsync_DayMissing_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();

        // Act
        var result = await days.DeleteDayAsync(MinistryDay, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>();
        ShouldHaveReleasedTheWriteLock(days);
    }
}
