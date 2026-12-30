using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    public async Task Info_DecodedDay_HoldsTheDaysValues()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var (day, _, _) = await DayAsync(directory, faker, active: 5, exempt: 3);
        using var dayScope = day;

        // Act
        var info = day.Info;

        // Assert
        info.ShouldBe(new WhiteListFlatFileDayInfo(new DateTime(2026, 12, 12), 4321, [Mask], 5, 3));
        info.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        info.Masks.ShouldBeSameAs(day.Masks);
        day.Info.ShouldBeSameAs(info);
    }
}
