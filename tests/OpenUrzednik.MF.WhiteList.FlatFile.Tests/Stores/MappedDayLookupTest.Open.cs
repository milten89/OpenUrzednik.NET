using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class MappedDayLookupTest
{
    [Fact]
    public async Task Open_DayItsFileHolds_KeepsTheView()
    {
        // Arrange
        using var day = await StoreDays.MinistryAsync(_directory);
        using var view = MappedView.Open(day.CurrentPath, 1)!;

        // Act
        var result = MappedDayLookup.Open(view, ArchiveFixtures.Day);

        // Assert
        using var lookup = result.Value;
        view.IsDisposed.ShouldBeFalse();
        lookup.FileLength.ShouldBe(view.Length);
    }

    [Fact]
    public async Task Open_OtherDay_UnmapsTheView()
    {
        // Arrange
        using var day = await StoreDays.MinistryAsync(_directory);
        using var view = MappedView.Open(day.CurrentPath, 1)!;

        // Act
        var result = MappedDayLookup.Open(view, ArchiveFixtures.Day.AddDays(1));

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        view.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void Open_NoView_ReturnsHeaderInvalid()
    {
        // Act
        var result = MappedDayLookup.Open((MappedView?)null, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
    }
}
