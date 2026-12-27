using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

// HexDigits.TryDecode: the BCL's Convert.FromHexString on net10.0 (so these tests also compare the reference with .NET's decoder), the
// table decoder on net472.
public sealed partial class HexDigitsTest
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TryDecode_EveryByteValueInAHash_DecodesItInAnyCase(bool highUpper, bool lowUpper)
    {
        // Act & Assert
        CheckEveryByteValueInAHash(HexDigits.TryDecode, highUpper, lowUpper);
    }

    [Fact]
    public void TryDecode_EveryByteValueAsADigit_AcceptsTheHexDigitsOnly()
    {
        // Act & Assert
        CheckEveryByteValueAsADigit(HexDigits.TryDecode);
    }

    [Fact]
    public void TryDecode_AnInvalidByteAtEveryPosition_ReturnsFalse()
    {
        // Act & Assert
        CheckAnInvalidByteAtEveryPosition(HexDigits.TryDecode);
    }

    [Fact]
    public void TryDecode_SeveralInvalidBytes_ReturnsFalse()
    {
        // Act & Assert
        CheckSeveralInvalidBytes(HexDigits.TryDecode);
    }

    [Fact]
    public void TryDecode_EverySize_DecodesTheValidDigitsAndRejectsAnInvalidOne()
    {
        // Act & Assert
        CheckEverySize(HexDigits.TryDecode);
    }

    [Fact]
    public void TryDecode_RandomTexts_AgreeWithTheReference()
    {
        // Act & Assert
        CheckRandomTexts(HexDigits.TryDecode);
    }
}
