using System.Buffers.Binary;
using System.IO.Hashing;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The block table's arithmetic and checksums (#506), and the layout that places the table.
public class BlockTableTest
{
    [Theory]
    [InlineData(0, 4096)]
    [InlineData(1, 8192)]
    [InlineData(129, 532_480)]
    [InlineData(2_097_343, 8_590_721_024)]
    public void Offset_Block_IsTheHeaderThenWholeBlocks(long block, long expected)
    {
        // Act & Assert
        BlockTable.Offset(block).ShouldBe(expected);
    }

    [Theory]
    [InlineData(4096, 0)]
    [InlineData(8191, 0)]
    [InlineData(8192, 1)]
    [InlineData(532_479, 128)]
    [InlineData(8_590_725_119, 2_097_343)]
    public void Of_Offset_IsTheBlockThatHoldsIt(long offset, long expected)
    {
        // Act & Assert
        BlockTable.Of(offset).ShouldBe(expected);
    }

    [Fact]
    public void Entry_Table_ReadsTheBlocksLittleEndianValue()
    {
        // Arrange
        var table = new byte[24];
        BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(8), 0x0102_0304_0506_0708);
        BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(16), ulong.MaxValue - 1);

        // Act & Assert
        BlockTable.Entry(table, 0).ShouldBe(0UL);
        BlockTable.Entry(table, 1).ShouldBe(0x0102_0304_0506_0708UL);
        BlockTable.Entry(table, 2).ShouldBe(ulong.MaxValue - 1);
    }

    [Fact]
    public void Hash_Block_IsItsXxHash3WithSeedZero()
    {
        // Arrange
        var block = Enumerable.Range(0, 4096).Select(i => (byte)(i * 7)).ToArray();

        // Act & Assert
        BlockTable.Hash(block).ShouldBe(XxHash3.HashToUInt64(block, 0));
    }

    [Fact]
    public void Checksum_HeaderAndTable_IsTheXxHash128OfTheFieldsThenTheTable()
    {
        // Arrange: the bytes from the checksum on don't count.
        var header = Enumerable.Range(0, BinaryDayFormat.HeaderLength).Select(i => (byte)i).ToArray();
        var table = Enumerable.Range(0, 40).Select(i => (byte)(255 - i)).ToArray();
        var reference = new XxHash128();
        reference.Append(header.AsSpan(0, BinaryDayFormat.ChecksumOffset));
        reference.Append(table);
        var other = (byte[])header.Clone();
        other[BinaryDayFormat.ChecksumOffset] ^= 0xFF;
        other[BinaryDayFormat.HeaderLength - 1] ^= 0xFF;
        var checksum = new byte[BinaryDayFormat.ChecksumLength];
        var otherChecksum = new byte[BinaryDayFormat.ChecksumLength];

        // Act
        BlockTable.Checksum(header, table, checksum);
        BlockTable.Checksum(other, table, otherChecksum);

        // Assert
        checksum.ShouldBe(reference.GetHashAndReset());
        otherChecksum.ShouldBe(checksum);
    }

    [Theory]
    [InlineData(64, 0, 0, 532_480, 129)]
    [InlineData(64, 0, 1, 536_576, 130)]
    [InlineData(63, 0, 0, 532_480, 129)]
    [InlineData(0, 0, 0, 528_384, 128)]
    [InlineData(0, 0, 157, 532_480, 129)]
    [InlineData(0, 0, 158, 536_576, 130)]
    public void Layout_Counts_PutsTheTableAtTheNextBlockAfterTheMasks(long active, long exempt, int masks, long tableOffset, long blocks)
    {
        // Act
        var layout = new BinaryDayLayout(active, exempt, masks);

        // Assert
        layout.MasksEnd.ShouldBe(layout.MasksOffset + (masks * 26L));
        layout.TableOffset.ShouldBe(tableOffset);
        layout.BlockCount.ShouldBe(blocks);
        layout.TableLength.ShouldBe(blocks * 8);
        layout.FileLength.ShouldBe(tableOffset + (blocks * 8));
    }
}
