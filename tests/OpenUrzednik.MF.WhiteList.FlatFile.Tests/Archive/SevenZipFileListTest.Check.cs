using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipFileListTest
{
    [Fact]
    public void Check_SevenZipsFileList_Passes()
    {
        // Act & Assert
        Build().ShouldBe(Valid);
        SevenZipFileList.Check([.. Valid, 0x0D, 0x02], FileListPosition).ShouldBeNull();
    }

    [Fact]
    public void Check_EndOfTheStreamsInformation_Passes()
    {
        // Act & Assert: no kSubStreamsInfo, one entry.
        SevenZipFileList.Check(Build(next: 0x00), FileListPosition).ShouldBeNull();
    }

    [Theory]
    [InlineData(0x05)]   // kFilesInfo
    [InlineData(0x09)]   // kSize
    [InlineData(0x0A)]   // kCRC
    public void Check_OtherFieldAfterTheFolder_IsRefused(byte next)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(next: next), FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }

    [Theory]
    [InlineData(0)]    // kHeader
    [InlineData(1)]    // kMainStreamsInfo (0x03 would be kAdditionalStreamsInfo)
    [InlineData(2)]    // kPackInfo
    [InlineData(4)]    // one packed stream
    [InlineData(5)]    // kSize
    [InlineData(8)]    // kEnd
    [InlineData(9)]    // kUnPackInfo
    [InlineData(10)]   // kFolder
    [InlineData(11)]   // one folder
    [InlineData(12)]   // not external
    [InlineData(13)]   // one coder
    [InlineData(18)]   // kCodersUnPackSize
    [InlineData(21)]   // kEnd of the folder's information
    public void Check_OtherStructure_IsRefused(int index)
    {
        // Arrange
        var fileList = (byte[])Valid.Clone();
        fileList[index] ^= 0x02;

        // Act & Assert
        SevenZipFileList.Check(fileList, FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }

    [Fact]
    public void Check_AdditionalStreams_IsRefused()
    {
        // Arrange
        var fileList = (byte[])Valid.Clone();
        fileList[1] = 0x03;

        // Act & Assert
        SevenZipFileList.Check(fileList, FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }

    [Fact]
    public void Check_EveryCut_IsRefused()
    {
        for (var length = 0; length < Valid.Length; length++)
        {
            // Act & Assert
            SevenZipFileList.Check(Valid.AsSpan(0, length), FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage, Invariant($"length {length}"));
        }
    }

    [Theory]
    [InlineData(0x31)]   // a complex coder
    [InlineData(0x61)]   // bit 6
    [InlineData(0xA1)]   // bit 7
    public void Check_CoderFlagsOutOfLayout_IsRefused(byte flags)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: [flags, 0x21, 0x01, 0x00]), FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }

    [Theory]
    [InlineData(FileListPosition + 1, FileListPosition)]   // past the file list's start
    [InlineData(1UL, FileListPosition)]
    [InlineData(FileListPosition + 1, 0UL)]
    [InlineData(ulong.MaxValue, 1UL)]                      // the end would overflow
    [InlineData(1UL, ulong.MaxValue)]
    public void Check_DataPastTheFileList_IsRefused(ulong packPosition, ulong packSize)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(packPosition, packSize), FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }

    [Theory]
    [InlineData(FileListPosition, 0UL)]                    // empty, where the file list starts
    [InlineData(1UL, FileListPosition - 1)]
    public void Check_DataEndingAtTheFileList_Passes(ulong packPosition, ulong packSize)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(packPosition, packSize), FileListPosition).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(26)]    // the ministry's 32 MiB
    [InlineData(SevenZipFileList.MaxLzma2Property)]
    public void Check_Lzma2UpToTheLimit_Passes(byte property)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: [0x21, 0x21, 0x01, property]), FileListPosition).ShouldBeNull();
    }

    [Theory]
    [InlineData(SevenZipFileList.MaxLzma2Property + 1)]   // 96 MiB
    [InlineData(40)]                                      // 4 GiB - 1
    [InlineData(255)]                                     // not a dictionary
    public void Check_Lzma2OverTheLimit_IsRefused(byte property)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: [0x21, 0x21, 0x01, property]), FileListPosition).ShouldBe(SevenZipFileList.DictionaryMessage);
    }

    [Theory]
    [InlineData(0U)]
    [InlineData(32U << 20)]
    [InlineData(SevenZipFileList.MaxDictionary)]
    public void Check_LzmaUpToTheLimit_Passes(uint dictionary)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: LzmaWithDictionary(dictionary)), FileListPosition).ShouldBeNull();
    }

    [Theory]
    [InlineData(SevenZipFileList.MaxDictionary + 1)]
    [InlineData(uint.MaxValue)]
    public void Check_LzmaOverTheLimit_IsRefused(uint dictionary)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: LzmaWithDictionary(dictionary)), FileListPosition).ShouldBe(SevenZipFileList.DictionaryMessage);
    }

    [Theory]
    [InlineData(new byte[] { 0x21, 0x22, 0x01, 0x00 })]                                                  // LZMA2's flags, another id
    [InlineData(new byte[] { 0x21, 0x20, 0x01, 0x00 })]
    [InlineData(new byte[] { 0x21, 0x21, 0x02, 0x00, 0x00 })]                                            // two property bytes
    [InlineData(new byte[] { 0x21, 0x21, 0x00 })]                                                        // none
    [InlineData(new byte[] { 0x01, 0x21 })]                                                              // no properties at all
    [InlineData(new byte[] { 0x22, 0x00, 0x21, 0x01, 0x00 })]                                            // a 2-byte id ending in 21
    [InlineData(new byte[] { 0x01, 0x00 })]                                                              // Copy
    [InlineData(new byte[] { 0x23, 0x03, 0x04, 0x01, 0x05, 0x06, 0x00, 0x00, 0x01, 0x00 })]              // PPMd
    [InlineData(new byte[] { 0x03, 0x04, 0x02, 0x02 })]                                                  // BZip2
    [InlineData(new byte[] { 0x23, 0x02, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // LZMA's id, first byte
    [InlineData(new byte[] { 0x23, 0x03, 0x00, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // second byte
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x00, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00 })]              // third byte
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x01, 0x04, 0x5D, 0x00, 0x10, 0x00 })]                    // 4 properties
    [InlineData(new byte[] { 0x23, 0x03, 0x01, 0x01, 0x05, 0xE1, 0x00, 0x10, 0x00, 0x00 })]              // lc, lp and pb out of range
    public void Check_OtherCoder_IsRefused(byte[] coder)
    {
        // Act & Assert
        SevenZipFileList.Check(Build(coder: coder), FileListPosition).ShouldBe(SevenZipFileList.MethodMessage);
    }

    [Fact]
    public void Check_LzmaWithTheLargestPropertyByte_Passes()
    {
        // Act & Assert: lc 8, lp 4, pb 4.
        SevenZipFileList.Check(Build(coder: [0x23, 0x03, 0x01, 0x01, 0x05, 0xE0, 0x00, 0x10, 0x00, 0x00]), FileListPosition).ShouldBeNull();
    }

    [Fact]
    public void Check_DataPastTheFileListWithAnotherCoder_IsTheLayout()
    {
        // Act & Assert
        SevenZipFileList.Check(Build(packPosition: FileListPosition + 1, coder: [0x01, 0x00]), FileListPosition).ShouldBe(SevenZipFileList.LayoutMessage);
    }
}
