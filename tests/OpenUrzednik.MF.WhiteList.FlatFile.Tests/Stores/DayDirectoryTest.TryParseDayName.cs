using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Theory]
    [InlineData("20191121.bin", 2019, 11, 21)]
    [InlineData("00010101.bin", 1, 1, 1)]
    [InlineData("99991231.bin", 9999, 12, 31)]
    public void TryParseDayName_DayFile_ReturnsItsDay(string name, int year, int month, int day)
    {
        // Act
        var parsed = DayDirectory.TryParseDayName(name, out var date);

        // Assert
        parsed.ShouldBeTrue();
        date.ShouldBe(new DateOnly(year, month, day));
    }

    [Theory]
    [InlineData("2019112.bin")]
    [InlineData("201911211.bin")]
    [InlineData("20191121.bim")]
    [InlineData("20191121xbin")]
    [InlineData("2019112a.bin")]
    [InlineData("2019112/.bin")]
    [InlineData("2019112:.bin")]
    [InlineData("20191321.bin")]
    [InlineData("20190229.bin")]
    [InlineData("00000101.bin")]
    [InlineData("")]
    public void TryParseDayName_OtherName_IsFalse(string name)
    {
        // Act & Assert
        DayDirectory.TryParseDayName(name, out _).ShouldBeFalse();
    }
}
