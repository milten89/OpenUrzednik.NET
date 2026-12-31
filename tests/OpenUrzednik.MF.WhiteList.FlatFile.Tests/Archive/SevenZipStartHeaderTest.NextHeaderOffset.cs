using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    [Fact]
    public void NextHeaderOffset_SevenZipsHeader_IsAfterTheData()
    {
        // Act & Assert: valid.7z's packed data (1,652 bytes) and packed file list (113 bytes) come first.
        SevenZipStartHeader.NextHeaderOffset(ValidHeader()).ShouldBe(1765UL);
    }

    [Fact]
    public void NextHeaderOffset_AllEightBytes_ReadsThemLittleEndian()
    {
        // Act & Assert
        SevenZipStartHeader.NextHeaderOffset(Header(0x0102030405060708, 1)).ShouldBe(0x0102030405060708UL);
    }
}
