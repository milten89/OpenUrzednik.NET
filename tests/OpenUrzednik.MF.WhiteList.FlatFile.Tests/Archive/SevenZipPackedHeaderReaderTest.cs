using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// SevenZipPackedHeader.Reader, a ref struct: each test reads in a synchronous method.
public sealed class SevenZipPackedHeaderReaderTest
{
    public static TheoryData<ulong> Numbers()
    {
        var numbers = new TheoryData<ulong> { 0, 1, 0x7F, ulong.MaxValue, 0x0102030405060708 };
        // The largest value of each length and the smallest of the next one: 2^7, 2^14, ..., 2^56.
        for (var bits = 7; bits <= 56; bits += 7)
        {
            numbers.Add((1UL << bits) - 1);
            numbers.Add(1UL << bits);
        }

        numbers.Add(ulong.MaxValue >> 8);
        return numbers;
    }

    [Theory]
    [MemberData(nameof(Numbers))]
    public void Number_EncodedValue_ReadsItAndOnlyIt(ulong value)
    {
        // Arrange: the number, then a byte that must stay unread.
        byte[] bytes = [.. SevenZipPackedHeaderTest.Encode(value), 0xAB];
        var reader = new SevenZipPackedHeader.Reader(bytes);

        // Act
        var read = reader.Number();

        // Assert
        read.ShouldBe(value);
        reader.Byte().ShouldBe(0xAB);
        reader.Failed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(new byte[] { 0x81, 0x02 }, 0x0102UL)]                 // the first byte's bits are the highest ones
    [InlineData(new byte[] { 0xC3, 0x02, 0x01 }, 0x030102UL)]
    [InlineData(new byte[] { 0x80, 0xFF }, 0xFFUL)]
    public void Number_KnownBytes_IsTheValue(byte[] bytes, ulong value)
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader(bytes);

        // Act & Assert
        reader.Number().ShouldBe(value);
        reader.Failed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x80 })]
    [InlineData(new byte[] { 0xFF, 1, 2, 3, 4, 5, 6, 7 })]
    public void Number_Cut_Fails(byte[] bytes)
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader(bytes);

        // Act
        reader.Number();

        // Assert
        reader.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Byte_AtTheEnd_FailsAndReturnsZero()
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader([0x17]);
        reader.Byte();

        // Act & Assert
        reader.Byte().ShouldBe(0);
        reader.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Advance_TheRest_LeavesNothing()
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader([1, 2, 3]);

        // Act
        reader.Advance(3);

        // Assert
        reader.Failed.ShouldBeFalse();
        reader.Byte();
        reader.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Advance_Part_ReadsWhatFollows()
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader([1, 2, 3]);

        // Act
        reader.Advance(2);

        // Assert
        reader.Byte().ShouldBe(3);
        reader.Failed.ShouldBeFalse();
    }

    [Theory]
    [InlineData(4UL)]
    [InlineData(ulong.MaxValue)]
    public void Advance_PastTheEnd_FailsWithoutThrowing(ulong count)
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader([1, 2, 3]);

        // Act
        reader.Advance(count);

        // Assert
        reader.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Expect_OtherByte_Fails()
    {
        // Arrange
        var reader = new SevenZipPackedHeader.Reader([1, 2]);

        // Act
        reader.Expect(1);
        var afterMatch = reader.Failed;
        reader.Expect(3);

        // Assert
        afterMatch.ShouldBeFalse();
        reader.Failed.ShouldBeTrue();
    }
}
