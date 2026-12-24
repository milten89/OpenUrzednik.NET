using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipPackedHeaderTest
{
    [Fact]
    public void Check_SevenZipsPackedHeader_Passes()
    {
        // Arrange
        var header = ArchiveFixtures.NextHeader(ArchiveFixtures.Bytes("valid.7z"));

        // Act & Assert
        header.ShouldBe(Encoded(158));
        SevenZipPackedHeader.Check(header).ShouldBeNull();
    }

    [Theory]
    [InlineData(0x01)]   // kHeader: the file list isn't packed
    [InlineData(0x00)]   // not a header SharpCompress reads: left to it
    public void Check_NotAPackedHeader_Passes(byte first)
    {
        // Arrange
        var header = Encoded(SevenZipPackedHeader.MaxUnpackSize + 1);
        header[0] = first;

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBeNull();
    }

    [Fact]
    public void Check_UnpackSizeAtTheLimit_Passes()
    {
        // Act & Assert
        SevenZipPackedHeader.Check(Encoded(SevenZipPackedHeader.MaxUnpackSize)).ShouldBeNull();
    }

    [Theory]
    [InlineData(SevenZipPackedHeader.MaxUnpackSize + 1)]
    [InlineData(ulong.MaxValue)]
    public void Check_UnpackSizeOverTheLimit_IsTooLarge(ulong size)
    {
        // Act & Assert
        SevenZipPackedHeader.Check(Encoded(size)).ShouldBe(SevenZipPackedHeader.TooLargeMessage);
    }

    [Theory]
    [InlineData(1)]    // kPackInfo
    [InlineData(4)]    // one packed stream
    [InlineData(5)]    // kSize
    [InlineData(7)]    // kEnd
    [InlineData(8)]    // kUnPackInfo
    [InlineData(9)]    // kFolder
    [InlineData(10)]   // one folder
    [InlineData(11)]   // not external
    [InlineData(12)]   // one coder
    [InlineData(23)]   // kCodersUnPackSize
    public void Check_OtherLayout_IsInvalid(int index)
    {
        // Arrange
        var header = Encoded(158);
        header[index] ^= 0x02;

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBe(SevenZipPackedHeader.InvalidMessage);
    }

    [Theory]
    [InlineData(0x33)]   // a complex coder
    [InlineData(0x63)]   // bit 6
    [InlineData(0xA3)]   // bit 7
    public void Check_CoderFlagsOutOfLayout_IsInvalid(byte flags)
    {
        // Arrange
        var header = Encoded(158);
        header[FlagsIndex] = flags;

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBe(SevenZipPackedHeader.InvalidMessage);
    }

    [Fact]
    public void Check_CoderWithoutProperties_Passes()
    {
        // Arrange: flags 0x03 and no properties.
        byte[] header = [.. Prefix.AsSpan(0, FlagsIndex), 0x03, 0x03, 0x01, 0x01, 0x0C, .. Encode(158)];

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBeNull();
    }

    [Fact]
    public void Check_LongerCoderId_SkipsIt()
    {
        // Arrange: a 4-byte id.
        byte[] header = [.. Prefix.AsSpan(0, FlagsIndex), 0x24, 0x03, 0x01, 0x01, 0x01, .. Prefix.AsSpan(FlagsIndex + 4), .. Encode(158)];

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBeNull();
    }

    [Fact]
    public void Check_TooManyPropertiesForTheHeader_IsInvalid()
    {
        // Arrange: properties longer than what follows.
        var header = Encoded(158);
        header[17] = 0x7F;

        // Act & Assert
        SevenZipPackedHeader.Check(header).ShouldBe(SevenZipPackedHeader.InvalidMessage);
    }

    [Fact]
    public void Check_EveryCutBeforeTheEndOfTheUnpackSize_IsInvalid()
    {
        // Arrange: the size of 1 MiB + 1 takes 3 bytes, so a cut inside it is also covered.
        var header = Encoded(SevenZipPackedHeader.MaxUnpackSize + 1);
        var end = Prefix.Length + 3;

        for (var length = 1; length < end; length++)
        {
            // Act & Assert
            SevenZipPackedHeader.Check(header.AsSpan(0, length)).ShouldBe(SevenZipPackedHeader.InvalidMessage, Invariant($"length {length}"));
        }
    }
}
