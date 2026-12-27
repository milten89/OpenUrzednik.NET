using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

// HexDigits.TryDecodeTable: the netstandard2.0 decoder, compiled and tested on every target. It takes a destination of half the text's size.
public sealed partial class HexDigitsTest
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TryDecodeTable_EveryByteValueInAHash_DecodesItInAnyCase(bool highUpper, bool lowUpper)
    {
        // Act & Assert
        CheckEveryByteValueInAHash(HexDigits.TryDecodeTable, highUpper, lowUpper);
    }

    [Fact]
    public void TryDecodeTable_EveryByteValueAsADigit_AcceptsTheHexDigitsOnly()
    {
        // Act & Assert
        CheckEveryByteValueAsADigit(HexDigits.TryDecodeTable);
    }

    [Fact]
    public void TryDecodeTable_AnInvalidByteAtEveryPosition_ReturnsFalse()
    {
        // Act & Assert
        CheckAnInvalidByteAtEveryPosition(HexDigits.TryDecodeTable);
    }

    [Fact]
    public void TryDecodeTable_SeveralInvalidBytes_ReturnsFalse()
    {
        // Act & Assert
        CheckSeveralInvalidBytes(HexDigits.TryDecodeTable);
    }

    [Fact]
    public void TryDecodeTable_EverySize_DecodesTheValidDigitsAndRejectsAnInvalidOne()
    {
        // Act & Assert
        CheckEverySize(HexDigits.TryDecodeTable);
    }

    [Fact]
    public void TryDecodeTable_RandomTexts_AgreeWithTheReference()
    {
        // Act & Assert
        CheckRandomTexts(HexDigits.TryDecodeTable);
    }
}
