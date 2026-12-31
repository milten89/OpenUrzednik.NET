using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    [Fact]
    public void NextHeaderStart_SevenZipsHeader_IsTheOffsetAfterTheStartHeader()
    {
        // Act & Assert: the offset of valid.7z's next header (1,765) counts from the end of the 32-byte start header.
        SevenZipStartHeader.NextHeaderStart(ValidHeader()).ShouldBe(SevenZipStartHeader.Length + 1765L);
    }

    [Fact]
    public void NextHeaderStart_LargeOffset_AddsTheStartHeaderWithoutOverflow()
    {
        // Act & Assert
        SevenZipStartHeader.NextHeaderStart(Header(0x0102030405060708, 1)).ShouldBe(SevenZipStartHeader.Length + 0x0102030405060708L);
    }
}
