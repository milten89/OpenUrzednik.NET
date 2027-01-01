using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayLookupTest
{
    // The candidates as an array, which Find reads as a span, or as another list, which it reads through the interface (#547).
    private static IReadOnlyList<WhiteListFlatFileHash> Candidates(bool array, params WhiteListFlatFileHash[] hashes)
        => array ? hashes : hashes.ToList().AsReadOnly();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Find_SeveralCandidates_ReturnsTheLowestThatEitherListHolds(bool array)
    {
        // Arrange: candidate 1 is only exempt, candidate 2 only active.
        var hashes = Hashes(4);
        using var lookup = new SetDayLookup([hashes[2]], [hashes[1]]);

        // Act
        var result = lookup.Find(Candidates(array, hashes[0], hashes[1], hashes[2], hashes[3]));

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Exempt(1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Find_CandidateInBothLists_ReturnsActive(bool array)
    {
        // Arrange
        var hashes = Hashes(3);
        using var lookup = new SetDayLookup([hashes[2]], [hashes[2]]);

        // Act
        var result = lookup.Find(Candidates(array, hashes[0], hashes[1], hashes[2]));

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.Active(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Find_NoCandidateMatches_ReturnsNone(bool array)
    {
        // Arrange
        var hashes = Hashes(4);
        using var lookup = new SetDayLookup([hashes[3]], [hashes[3]]);

        // Act
        var result = lookup.Find(Candidates(array, hashes[0], hashes[1], hashes[2]));

        // Assert
        result.Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Theory]
    [InlineData(true, WhiteListFlatFileList.Active, "activeIndex")]
    [InlineData(true, WhiteListFlatFileList.Exempt, "exemptIndex")]
    [InlineData(false, WhiteListFlatFileList.Active, "activeIndex")]
    [InlineData(false, WhiteListFlatFileList.Exempt, "exemptIndex")]
    public void Find_ListIndexDamaged_ReturnsHeaderInvalidOfThatList(bool array, WhiteListFlatFileList list, string field)
    {
        // Arrange: candidate 1's lookup finds the list's index damaged; candidate 2 would match.
        var hashes = Hashes(3);
        using var lookup = new SetDayLookup([hashes[2]], [hashes[2]], [hashes[1]], list, SetDayLookup.DamagedIndex);

        // Act
        var result = lookup.Find(Candidates(array, hashes[0], hashes[1], hashes[2]));

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe(field);
    }

    [Theory]
    [InlineData(true, WhiteListFlatFileList.Active)]
    [InlineData(true, WhiteListFlatFileList.Exempt)]
    [InlineData(false, WhiteListFlatFileList.Active)]
    [InlineData(false, WhiteListFlatFileList.Exempt)]
    public void Find_BlockDamaged_ReturnsBlockDamagedAtItsOffset(bool array, WhiteListFlatFileList list)
    {
        // Arrange: candidate 1's lookup reads a damaged block; candidate 2 would match.
        var hashes = Hashes(3);
        using var lookup = new SetDayLookup([hashes[2]], [hashes[2]], [hashes[1]], list, SetDayLookup.DamagedBlock);

        // Act
        var result = lookup.Find(Candidates(array, hashes[0], hashes[1], hashes[2]));

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(8192);
    }
}
