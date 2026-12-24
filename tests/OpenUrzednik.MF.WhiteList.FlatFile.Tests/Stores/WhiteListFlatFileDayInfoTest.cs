using System.Diagnostics.CodeAnalysis;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed class WhiteListFlatFileDayInfoTest
{
    private static readonly DateTime Day = new(2026, 12, 12);

    [Fact]
    public void Equals_SameValuesAndMasks_IsTrue()
    {
        // Arrange: equal masks in other list instances.
        var info = new WhiteListFlatFileDayInfo(Day, 5000, ["XX10205561YYYYXXXXXXXXXXXX"], 15, 2);
        var other = new WhiteListFlatFileDayInfo(Day, 5000, new List<string> { "XX10205561YYYYXXXXXXXXXXXX" }, 15, 2);

        // Act & Assert
        info.Equals(other).ShouldBeTrue();
        info.GetHashCode().ShouldBe(other.GetHashCode());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [SuppressMessage("Reliability", "CA1508:Avoid dead conditional code", Justification = "The test calls Equals with null on purpose.")]
    public void Equals_OneValueDiffers_IsFalse(int differs)
    {
        // Arrange
        var info = new WhiteListFlatFileDayInfo(Day, 5000, ["XX10205561YYYYXXXXXXXXXXXX"], 15, 2);
        var other = new WhiteListFlatFileDayInfo(
            differs == 0 ? Day.AddDays(1) : Day,
            differs == 1 ? 5001 : 5000,
            [differs == 2 ? "XX10205561YYYYYXXXXXXXXXXX" : "XX10205561YYYYXXXXXXXXXXXX"],
            differs == 3 ? 16 : 15,
            differs == 4 ? 3 : 2);

        // Act & Assert
        info.Equals(other).ShouldBeFalse();
        info.Equals(null).ShouldBeFalse();
    }
}
