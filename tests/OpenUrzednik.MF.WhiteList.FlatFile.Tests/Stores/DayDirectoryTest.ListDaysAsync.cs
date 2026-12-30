using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public async Task ListDaysAsync_Always_ReleasesTheWriteLock()
    {
        // Arrange
        using var days = CreateDays();
        WriteShortDayFile();

        // Act
        var result = await days.ListDaysAsync(Token);

        // Assert
        result.Value.ShouldHaveSingleItem().ShouldBe(new DateTime(2019, 11, 21));
        ShouldHaveReleasedTheWriteLock(days);
    }
}
