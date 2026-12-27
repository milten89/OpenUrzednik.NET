using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

public sealed class WhiteListFlatFileRefreshResultTest
{
    private static readonly WhiteListFlatFileDayInfo Day = new(new DateTime(2019, 11, 21), 5000, [], 1, 2);

    [Fact]
    public void Constructor_Values_KeepsThem()
    {
        // Arrange
        DateTime[] deletedDays = [new(2019, 11, 19)];

        // Act
        var sut = new WhiteListFlatFileRefreshResult(Day, WhiteListFlatFileRefreshSource.Download, deletedDays, replacedDamagedArchive: true);

        // Assert
        sut.Day.ShouldBeSameAs(Day);
        sut.Source.ShouldBe(WhiteListFlatFileRefreshSource.Download);
        sut.DeletedDays.ShouldBeSameAs(deletedDays);
        sut.ReplacedDamagedArchive.ShouldBeTrue();
    }

    public static TheoryData<WhiteListFlatFileRefreshResult, bool> Others => new()
    {
        // Equal values in other instances, then each value changed in turn.
        { new(Day with { Masks = [] }, WhiteListFlatFileRefreshSource.Archive, [new(2019, 11, 19), new(2019, 11, 18)], false), true },
        { new(Day with { ActiveCount = 3 }, WhiteListFlatFileRefreshSource.Archive, [new(2019, 11, 19), new(2019, 11, 18)], false), false },
        { new(Day, WhiteListFlatFileRefreshSource.Download, [new(2019, 11, 19), new(2019, 11, 18)], false), false },
        { new(Day, WhiteListFlatFileRefreshSource.Archive, [new(2019, 11, 18), new(2019, 11, 19)], false), false },
        { new(Day, WhiteListFlatFileRefreshSource.Archive, [new(2019, 11, 19), new(2019, 11, 18)], true), false },
    };

    [Theory]
    [MemberData(nameof(Others))]
    public void Equals_Other_ComparesEveryValueAndTheDeletedDaysInOrder(WhiteListFlatFileRefreshResult other, bool equal)
    {
        // Arrange
        var sut = new WhiteListFlatFileRefreshResult(Day, WhiteListFlatFileRefreshSource.Archive, [new(2019, 11, 19), new(2019, 11, 18)], false);

        // Act & Assert
        sut.Equals(other).ShouldBe(equal);
        (sut == other).ShouldBe(equal);
        if (equal)
            sut.GetHashCode().ShouldBe(other.GetHashCode());
    }

    [Fact]
    public void Constructor_NullDay_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefreshResult(null!, WhiteListFlatFileRefreshSource.HotStore, [], false))
            .ParamName.ShouldBe("day");
    }

    [Fact]
    public void Constructor_NullDeletedDays_ThrowsArgumentNullException()
    {
        // Act & Assert
        Should.Throw<ArgumentNullException>(() => new WhiteListFlatFileRefreshResult(Day, WhiteListFlatFileRefreshSource.HotStore, null!, false))
            .ParamName.ShouldBe("deletedDays");
    }
}
