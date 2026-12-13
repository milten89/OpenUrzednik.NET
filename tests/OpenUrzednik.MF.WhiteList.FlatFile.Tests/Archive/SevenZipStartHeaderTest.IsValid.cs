using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    private const long ValidLength = 1831;

    // Room for the largest next header the check accepts.
    private const long LargeLength = 1L << 20;

    [Fact]
    public void IsValid_SevenZipsHeader_IsTrue()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(ValidHeader(), ValidLength).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void IsValid_OtherSignature_IsFalse(int index)
    {
        // Arrange
        var header = ValidHeader();
        header[index] ^= 0x01;

        // Act & Assert
        SevenZipStartHeader.IsValid(header, ValidLength).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_MajorVersion1_IsFalse()
    {
        // Arrange
        var header = ValidHeader();
        header[6] = 1;

        // Act & Assert
        SevenZipStartHeader.IsValid(header, ValidLength).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_OtherMinorVersion_IsTrue()
    {
        // Arrange
        var header = ValidHeader();
        header[7] = 3;

        // Act & Assert
        SevenZipStartHeader.IsValid(header, ValidLength).ShouldBeTrue();
    }

    [Theory]
    [InlineData(8)]
    [InlineData(31)]
    public void IsValid_CrcMismatch_IsFalse(int index)
    {
        // Arrange: the CRC itself, or the last byte it covers.
        var header = ValidHeader();
        header[index] ^= 0x80;

        // Act & Assert
        SevenZipStartHeader.IsValid(header, ValidLength).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_EmptyNextHeader_IsFalse()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(0, 0), ValidLength).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_NextHeaderAtTheSizeLimit_IsTrue()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(0, SevenZipStartHeader.MaxNextHeaderSize), LargeLength).ShouldBeTrue();
    }

    [Fact]
    public void IsValid_NextHeaderOverTheSizeLimit_IsFalse()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(0, SevenZipStartHeader.MaxNextHeaderSize + 1), LargeLength).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_NextHeaderFillingTheFile_IsTrue()
    {
        // Act & Assert: 100 bytes after the start header, all of them the next header.
        SevenZipStartHeader.IsValid(Header(0, 100), SevenZipStartHeader.Length + 100).ShouldBeTrue();
    }

    [Fact]
    public void IsValid_NextHeaderLongerThanTheFile_IsFalse()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(0, 101), SevenZipStartHeader.Length + 100).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_NextHeaderEndingAtTheEnd_IsTrue()
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(60, 40), SevenZipStartHeader.Length + 100).ShouldBeTrue();
    }

    [Theory]
    [InlineData(61UL)]
    [InlineData(ulong.MaxValue)]
    public void IsValid_NextHeaderPastTheEnd_IsFalse(ulong offset)
    {
        // Act & Assert
        SevenZipStartHeader.IsValid(Header(offset, 40), SevenZipStartHeader.Length + 100).ShouldBeFalse();
    }
}
