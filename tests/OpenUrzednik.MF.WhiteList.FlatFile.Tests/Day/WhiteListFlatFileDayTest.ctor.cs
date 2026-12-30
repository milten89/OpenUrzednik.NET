using Bogus;

using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Day;

public sealed partial class WhiteListFlatFileDayTest
{
    [Fact]
    public async Task Ctor_DecodedDay_ExposesItsInfo()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();

        // Act
        var (day, _, _) = await DayAsync(directory, faker, active: 5, exempt: 3);
        using var dayScope = day;

        // Assert
        day.Date.ShouldBe(new DateTime(2026, 12, 12));
        day.Date.Kind.ShouldBe(DateTimeKind.Unspecified);
        day.TransformationCount.ShouldBe(4321);
        day.ActiveCount.ShouldBe(5);
        day.ExemptCount.ShouldBe(3);
        day.Masks.ShouldBe([Mask]);
    }
}
