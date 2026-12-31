using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipPackedHeaderTest
{
    [Fact]
    public void Check_SevenZipsPackedHeader_PassesWithItsFields()
    {
        // Arrange
        var header = ArchiveFixtures.NextHeader(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = Check(header);

        // Assert
        header.ShouldBe(Encoded(158));
        header.ShouldBe(Build());
        result.Error.ShouldBeNull();
        result.Refusal.ShouldBeNull();
        result.PackPosition.ShouldBe(ValidPackPosition);
        result.PackSize.ShouldBe((int)ValidPackSize);
        result.UnpackSize.ShouldBe(158);
        result.LzmaProperty.ShouldBe((byte)0x5D);
        result.Dictionary.ShouldBe(4096U);
        result.ExpectedCrc.ShouldBe(0x3B3BAC3DU);
    }

    [Theory]
    [InlineData(0x01)]   // kHeader: the file list isn't packed
    [InlineData(0x00)]   // not a header at all
    public void Check_NotAPackedHeader_IsRefused(byte first)
    {
        // Arrange: whatever follows.
        var header = Encoded(SevenZipPackedHeader.MaxUnpackSize + 1);
        header[0] = first;

        // Act
        var result = Check(header);

        // Assert
        result.Refusal.ShouldBe(SevenZipPackedHeader.PlainMessage);
        result.Error.ShouldBeNull();
    }

    [Fact]
    public void Check_UnpackSizeAtTheLimit_Passes()
    {
        // Act
        var result = Check(Encoded(SevenZipPackedHeader.MaxUnpackSize));

        // Assert
        result.Error.ShouldBeNull();
        result.Refusal.ShouldBeNull();
        result.UnpackSize.ShouldBe((int)SevenZipPackedHeader.MaxUnpackSize);
    }

    [Theory]
    [InlineData(SevenZipPackedHeader.MaxUnpackSize + 1)]
    [InlineData(ulong.MaxValue)]
    public void Check_UnpackSizeOverTheLimit_IsTooLarge(ulong size)
    {
        // Act & Assert
        Check(Encoded(size)).Error.ShouldBe(SevenZipPackedHeader.TooLargeMessage);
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
        Check(header).Error.ShouldBe(SevenZipPackedHeader.InvalidMessage);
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
        Check(header).Error.ShouldBe(SevenZipPackedHeader.InvalidMessage);
    }

    [Fact]
    public void Check_TooManyPropertiesForTheHeader_IsInvalid()
    {
        // Arrange: properties longer than what follows.
        var header = Encoded(158);
        header[17] = 0x7F;

        // Act & Assert
        Check(header).Error.ShouldBe(SevenZipPackedHeader.InvalidMessage);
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
            SevenZipPackedHeader.Check(header.AsSpan(0, length), length, ValidOffset).Error
                .ShouldBe(SevenZipPackedHeader.InvalidMessage, Invariant($"length {length}"));
        }
    }

    [Fact]
    public void Check_EveryCutAfterTheUnpackSize_IsRefused()
    {
        // Arrange: the CRC and the end markers cut short.
        var header = Encoded(158);
        var end = Prefix.Length + 2;

        for (var length = end; length < header.Length; length++)
        {
            // Act
            var result = SevenZipPackedHeader.Check(header.AsSpan(0, length), length, ValidOffset);

            // Assert
            result.Refusal.ShouldBe(SevenZipPackedHeader.MethodMessage, Invariant($"length {length}"));
            result.Error.ShouldBeNull();
        }
    }

    [Fact]
    public void Check_PrefixOfALongerNextHeader_IsRefused()
    {
        // Arrange: the bytes read are the ministry's layout, but the next header goes on.
        var header = Encoded(158);

        // Act & Assert
        SevenZipPackedHeader.Check(header, header.Length + 1, ValidOffset).Refusal.ShouldBe(SevenZipPackedHeader.MethodMessage);
    }

    [Fact]
    public void Check_TrailingByte_IsRefused()
    {
        // Act & Assert
        Check([.. Encoded(158), 0x00]).Refusal.ShouldBe(SevenZipPackedHeader.MethodMessage);
    }

    [Theory]
    [InlineData(0)]   // kCRC
    [InlineData(1)]   // all defined
    [InlineData(6)]   // kEnd of the folder's information
    [InlineData(7)]   // kEnd of the streams' information
    public void Check_OtherFieldsAfterTheUnpackSize_IsRefused(int index)
    {
        // Arrange
        var suffix = (byte[])Suffix.Clone();
        suffix[index] ^= 0x01;

        // Act
        var result = Check(Build(suffix: suffix));

        // Assert
        result.Refusal.ShouldBe(SevenZipPackedHeader.MethodMessage);
        result.Error.ShouldBeNull();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Check_AnyCrc_IsTheExpectedCrc(int index)
    {
        // Arrange
        var suffix = (byte[])Suffix.Clone();
        suffix[index] ^= 0xFF;

        // Act
        var result = Check(Build(suffix: suffix));

        // Assert
        result.Refusal.ShouldBeNull();
        result.ExpectedCrc.ShouldBe(BinaryPrimitives.ReadUInt32LittleEndian(suffix.AsSpan(2)));
    }

    [Theory]
    [InlineData(new byte[] { 0x03, 0x03, 0x01, 0x01 })]                                                  // no properties
    [InlineData(new byte[] { 0x24, 0x03, 0x01, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]        // a 4-byte id
    [InlineData(new byte[] { 0x22, 0x03, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]                    // a 2-byte id
    [InlineData(new byte[] { 0x23, 0x02, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // the id's first byte
    [InlineData(new byte[] { 0x23, 0x03, 0x00, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // its second byte
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x02, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // its third byte
    [InlineData(new byte[] { 0x23, 0x03, 0x04, 0x01, 0x05, 0x06, 0x00, 0x00, 0x01, 0x00 })]              // PPMd
    [InlineData(new byte[] { 0x21, 0x21, 0x01, 0x0C })]                                                  // LZMA2
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x01, 0x04, 0x5D, 0x00, 0x10, 0x00 })]                    // 4 properties
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x01, 0x06, 0x5D, 0x00, 0x10, 0x00, 0x00, 0x00 })]        // 6 properties
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x01, 0x05, 0xE1, 0x00, 0x10, 0x00, 0x00 })]              // lc, lp and pb out of range
    public void Check_OtherCoder_IsRefused(byte[] coder)
    {
        // Act
        var result = Check(Build(coder: coder));

        // Assert
        result.Refusal.ShouldBe(SevenZipPackedHeader.MethodMessage);
        result.Error.ShouldBeNull();
    }

    [Fact]
    public void Check_LargestLzmaPropertyByte_Passes()
    {
        // Arrange: lc 8, lp 4, pb 4.
        byte[] coder = [0x23, 0x03, 0x01, 0x01, 0x05, 0xE0, 0x00, 0x10, 0x00, 0x00];

        // Act
        var result = Check(Build(coder: coder));

        // Assert
        result.Refusal.ShouldBeNull();
        result.LzmaProperty.ShouldBe((byte)0xE0);
    }

    [Fact]
    public void Check_DictionaryAtTheLimit_Passes()
    {
        // Act
        var result = Check(Build(coder: LzmaWithDictionary(SevenZipPackedHeader.MaxDictionary)));

        // Assert
        result.Refusal.ShouldBeNull();
        result.Dictionary.ShouldBe(SevenZipPackedHeader.MaxDictionary);
    }

    [Theory]
    [InlineData(SevenZipPackedHeader.MaxDictionary + 1)]
    [InlineData(uint.MaxValue)]
    public void Check_DictionaryOverTheLimit_IsRefused(uint dictionary)
    {
        // Act
        var result = Check(Build(coder: LzmaWithDictionary(dictionary)));

        // Assert
        result.Refusal.ShouldBe(SevenZipPackedHeader.DictionaryMessage);
        result.Error.ShouldBeNull();
    }

    [Fact]
    public void Check_PackSizeAtTheLimit_Passes()
    {
        // Act
        var result = Check(Build(packPosition: 0, packSize: SevenZipPackedHeader.MaxPackSize), offset: SevenZipPackedHeader.MaxPackSize);

        // Assert
        result.Refusal.ShouldBeNull();
        result.PackPosition.ShouldBe(0UL);
        result.PackSize.ShouldBe((int)SevenZipPackedHeader.MaxPackSize);
    }

    [Fact]
    public void Check_PackSizeOverTheLimit_IsRefused()
    {
        // Act
        var result = Check(Build(packPosition: 0, packSize: SevenZipPackedHeader.MaxPackSize + 1), offset: SevenZipPackedHeader.MaxPackSize + 1);

        // Assert
        result.Refusal.ShouldBe(SevenZipPackedHeader.PackSizeMessage);
        result.Error.ShouldBeNull();
    }

    [Theory]
    [InlineData(ValidPackPosition + 1, ValidPackSize)]             // one byte past the next header's start
    [InlineData(ValidPackPosition, ValidPackSize + 1)]
    [InlineData(ValidOffset + 1, 0UL)]                             // starts after it
    [InlineData(ulong.MaxValue, 1UL)]                              // the end would overflow
    [InlineData(1UL, ulong.MaxValue)]
    [InlineData(ulong.MaxValue, ulong.MaxValue)]
    public void Check_PackedStreamOutsideTheArchive_IsAnError(ulong packPosition, ulong packSize)
    {
        // Act & Assert
        Check(Build(packPosition: packPosition, packSize: packSize)).Error.ShouldBe(SevenZipPackedHeader.OutsideMessage);
    }

    [Theory]
    [InlineData(ValidOffset, 0UL)]                                 // empty, where the next header starts
    [InlineData(0UL, ValidOffset)]                                 // all the data before the next header
    public void Check_PackedStreamEndingAtTheNextHeader_Passes(ulong packPosition, ulong packSize)
    {
        // Act
        var result = Check(Build(packPosition: packPosition, packSize: packSize));

        // Assert
        result.Error.ShouldBeNull();
        result.Refusal.ShouldBeNull();
        result.PackPosition.ShouldBe(packPosition);
        result.PackSize.ShouldBe((int)packSize);
    }

    [Fact]
    public void Check_DamageAndAnotherCoder_IsTheError()
    {
        // Act & Assert: the packed stream outside the archive wins over the coder.
        Check(Build(packPosition: ValidOffset, packSize: 1, coder: [0x21, 0x21, 0x01, 0x0C])).Error.ShouldBe(SevenZipPackedHeader.OutsideMessage);
    }

    [Fact]
    public void Check_UnpackSizeOverTheLimitAndOutside_IsTooLarge()
    {
        // Act & Assert
        Check(Build(packPosition: ValidOffset, packSize: 1, unpackSize: SevenZipPackedHeader.MaxUnpackSize + 1)).Error
            .ShouldBe(SevenZipPackedHeader.TooLargeMessage);
    }

    [Fact]
    public void Check_LargerDictionaryAndPackSize_IsTheDictionary()
    {
        // Act & Assert: the first rule broken.
        Check(Build(packPosition: 0, packSize: SevenZipPackedHeader.MaxPackSize + 1, coder: LzmaWithDictionary(SevenZipPackedHeader.MaxDictionary + 1)),
            offset: SevenZipPackedHeader.MaxPackSize + 1).Refusal.ShouldBe(SevenZipPackedHeader.DictionaryMessage);
    }
}
