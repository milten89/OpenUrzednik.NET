using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayHeaderTest
{
    [Fact]
    public void TryRead_WrittenHeader_ReadsEveryField()
    {
        // Arrange
        var header = Written(active: 3, exempt: 2, masks: 1, rounds: 5000);

        // Act
        var invalid = BinaryDayHeader.TryRead(header, out var read);

        // Assert
        invalid.ShouldBeNull();
        read.Date.ShouldBe(FlatFileSamples.SampleDay);
        read.TransformationCount.ShouldBe(5000);
        read.ActiveCount.ShouldBe(3);
        read.ExemptCount.ShouldBe(2);
        read.MaskCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(0, 0, 0, 1)]
    [InlineData(0, 0, 0, 100_000)]
    [InlineData(67_108_864, 0, 10_000, 1)]
    [InlineData(0, 67_108_864, 0, 1)]
    public void TryRead_CountsAtTheLimits_IsValid(long active, long exempt, int masks, int rounds)
    {
        // Act & Assert
        Read(Written(active, exempt, masks, rounds)).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void TryRead_OtherMagic_IsInvalidMagic(int index)
    {
        // Arrange
        var header = Written();
        header[index] ^= 0x20;

        // Act & Assert
        Read(header).ShouldBe("magic");
    }

    [Theory]
    [InlineData(BinaryDayFormat.VersionOffset, 2, "version")]
    [InlineData(BinaryDayFormat.VersionOffset, 0, "version")]
    [InlineData(BinaryDayFormat.HeaderLengthOffset, 4095, "headerLength")]
    [InlineData(BinaryDayFormat.DateOffset, 20261332, "date")]
    [InlineData(BinaryDayFormat.TransformationCountOffset, 0, "transformationCount")]
    [InlineData(BinaryDayFormat.TransformationCountOffset, 100_001, "transformationCount")]
    [InlineData(BinaryDayFormat.MaskCountOffset, -1, "maskCount")]
    [InlineData(BinaryDayFormat.MaskCountOffset, 10_001, "maskCount")]
    [InlineData(BinaryDayFormat.MaskLengthOffset, 25, "maskLength")]
    [InlineData(BinaryDayFormat.MaskLengthOffset, 27, "maskLength")]
    [InlineData(BinaryDayFormat.BlockSizeOffset, 4095, "blockSize")]
    [InlineData(BinaryDayFormat.BlockSizeOffset, 8192, "blockSize")]
    public void TryRead_Int32FieldOutOfRange_NamesTheField(int offset, int value, string field)
    {
        // Arrange
        var header = Written();
        DayCorruptions.SetInt32(header, offset, value);

        // Act & Assert
        Read(header).ShouldBe(field);
    }

    [Theory]
    [InlineData(BinaryDayFormat.ActiveCountOffset, -1, "activeCount")]
    [InlineData(BinaryDayFormat.ActiveCountOffset, 67_108_865, "activeCount")]
    [InlineData(BinaryDayFormat.ExemptCountOffset, -1, "exemptCount")]
    [InlineData(BinaryDayFormat.ExemptCountOffset, 67_108_865, "exemptCount")]
    public void TryRead_CountOutOfRange_NamesTheField(int offset, long value, string field)
    {
        // Arrange
        var header = Written();
        DayCorruptions.SetInt64(header, offset, value);

        // Act & Assert
        Read(header).ShouldBe(field);
    }

    [Theory]
    [InlineData(BinaryDayFormat.ActiveListOffsetOffset)]
    [InlineData(BinaryDayFormat.ExemptListOffsetOffset)]
    [InlineData(BinaryDayFormat.ActiveIndexOffsetOffset)]
    [InlineData(BinaryDayFormat.ExemptIndexOffsetOffset)]
    [InlineData(BinaryDayFormat.MasksOffsetOffset)]
    [InlineData(BinaryDayFormat.TableOffsetOffset)]
    public void TryRead_OffsetMoved_IsInvalidOffsets(int offset)
    {
        // Arrange
        var header = Written();
        header[offset] ^= 0x40;

        // Act & Assert
        Read(header).ShouldBe("offsets");
    }

    [Fact]
    public void TryRead_OtherFileLength_IsInvalidFileLength()
    {
        // Arrange
        var header = Written();
        header[BinaryDayFormat.FileLengthOffset] ^= 1;

        // Act & Assert
        Read(header).ShouldBe("fileLength");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void TryRead_OtherBlockCount_IsInvalidBlockCount(long change)
    {
        // Arrange
        var header = Written();
        DayCorruptions.SetInt64(header, BinaryDayFormat.BlockCountOffset, new BinaryDayLayout(3, 2, 1).BlockCount + change);

        // Act & Assert
        Read(header).ShouldBe("blockCount");
    }

    [Theory]
    [InlineData(BinaryDayFormat.ReservedOffset)]
    [InlineData(BinaryDayFormat.HeaderLength - 1)]
    public void TryRead_ReservedByteSet_IsInvalidReserved(int index)
    {
        // Arrange
        var header = Written();
        header[index] = 1;

        // Act & Assert
        Read(header).ShouldBe("reserved");
    }

    [Fact]
    public void TryRead_ChecksumBytes_AreNotChecked()
    {
        // Arrange: the checksum lies between the block size and the reserved bytes, and the validator and the store check it.
        var header = Written();
        header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).Fill(0xAB);

        // Act & Assert
        Read(header).ShouldBeNull();
    }
}
