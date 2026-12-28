using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed class BlockChecksTest
{
    // A layout of 100 blocks: 6,400 hashes of the active list and the 26-byte mask of one account, so the table follows its blocks.
    private static BinaryDayLayout Layout() => new(1536, 0, 1);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(64, 1)]
    [InlineData(65, 2)]
    [InlineData(130, 3)]
    [InlineData(2_101_441, 32_836)]
    public void BitmapWords_BlockCount_IsTheWordsOfOneBitEach(long blockCount, int expected)
    {
        // Act
        var words = BlockChecks.BitmapWords(blockCount);

        // Assert
        words.ShouldBe(expected);
    }

    [Fact]
    public void Verify_ActualEqualToExpected_MarksTheBlockAndReportsNothing()
    {
        // Arrange
        var checks = new BlockChecks(Layout());
        var damaged = new List<long>();
        checks.Damaged = damaged.Add;

        // Act
        var matched = checks.Verify(3, 7UL, 7UL);

        // Assert
        matched.ShouldBeTrue();
        (checks.IsVerified(2), checks.IsVerified(3), checks.IsVerified(4)).ShouldBe((false, true, false));
        damaged.ShouldBeEmpty();
    }

    [Fact]
    public void Verify_ActualDifferentFromExpected_MarksNothingAndReportsNothing()
    {
        // Arrange
        var checks = new BlockChecks(Layout());
        var damaged = new List<long>();
        checks.Damaged = damaged.Add;

        // Act
        var matched = checks.Verify(3, 7UL, 8UL);

        // Assert
        matched.ShouldBeFalse();
        checks.IsVerified(3).ShouldBeFalse();
        damaged.ShouldBeEmpty();
    }

    [Fact]
    public void Report_Block_TellsTheStoreItsOffsetOnce()
    {
        // Arrange
        var checks = new BlockChecks(Layout());
        var damaged = new List<long>();
        checks.Damaged = damaged.Add;

        // Act
        checks.Report(2);
        checks.Report(2);
        checks.Report(3);

        // Assert
        damaged.ShouldBe([BlockTable.Offset(2), BlockTable.Offset(3)]);
    }

    [Fact]
    public void Report_NobodyListens_Returns()
    {
        // Arrange
        var checks = new BlockChecks(Layout());

        // Act & Assert
        Should.NotThrow(() => checks.Report(1));
    }

    [Fact]
    public void AreVerified_BlocksOfARange_IsTrueOnlyWhenEveryOneIs()
    {
        // Arrange
        var checks = new BlockChecks(Layout());
        checks.Verify(4, 1UL, 1UL);
        checks.Verify(5, 1UL, 1UL);
        checks.Verify(7, 1UL, 1UL);

        // Act & Assert
        checks.AreVerified(4, 2).ShouldBeTrue();
        checks.AreVerified(4, 3).ShouldBeFalse();
        checks.AreVerified(3, 2).ShouldBeFalse();
        checks.AreVerified(7, 1).ShouldBeTrue();
        checks.AreVerified(4, 0).ShouldBeTrue();
    }

    [Fact]
    public void Ensure_BlocksAndEntries_ChecksOnlyTheBlocksNoLookupChecked()
    {
        // Arrange: blocks 10 and 11 hold bytes 1 and 2; the entries are their hashes, but block 10 was checked before.
        var checks = new BlockChecks(Layout());
        var blocks = new byte[2 * BinaryDayFormat.BlockSize];
        blocks.AsSpan(0, BinaryDayFormat.BlockSize).Fill(1);
        blocks.AsSpan(BinaryDayFormat.BlockSize).Fill(2);
        var entries = new byte[2 * BinaryDayFormat.BlockChecksumLength];
        BitConverter.GetBytes(BlockTable.Hash(blocks.AsSpan(0, BinaryDayFormat.BlockSize))).CopyTo(entries, 0);
        BitConverter.GetBytes(BlockTable.Hash(blocks.AsSpan(BinaryDayFormat.BlockSize))).CopyTo(entries, BinaryDayFormat.BlockChecksumLength);
        checks.Verify(10, 1UL, 1UL);
        entries[0] ^= 1;

        // Act
        var damagedOffset = checks.Ensure(blocks, entries, 10);

        // Assert: the entry of block 10 is wrong, but the check skipped the block, which a lookup verified; block 11 matched now.
        damagedOffset.ShouldBe(BlockChecks.NoneDamaged);
        checks.IsVerified(11).ShouldBeTrue();
    }

    [Fact]
    public void Ensure_BlockNotMatchingItsEntry_ReturnsItsOffsetAndReportsItOnce()
    {
        // Arrange
        var checks = new BlockChecks(Layout());
        var damaged = new List<long>();
        checks.Damaged = damaged.Add;
        var blocks = new byte[2 * BinaryDayFormat.BlockSize];
        var entries = new byte[2 * BinaryDayFormat.BlockChecksumLength];
        BitConverter.GetBytes(BlockTable.Hash(blocks.AsSpan(0, BinaryDayFormat.BlockSize))).CopyTo(entries, 0);

        // Act
        var first = checks.Ensure(blocks, entries, 20);
        var again = checks.Ensure(blocks, entries, 20);

        // Assert: block 20 matched, block 21's entry is zeros.
        first.ShouldBe(BlockTable.Offset(21));
        again.ShouldBe(BlockTable.Offset(21));
        (checks.IsVerified(20), checks.IsVerified(21)).ShouldBe((true, false));
        damaged.ShouldBe([BlockTable.Offset(21)]);
    }
}
