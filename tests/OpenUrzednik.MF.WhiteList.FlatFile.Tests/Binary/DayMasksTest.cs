using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class DayMasksTest
{
    [Theory]
    [InlineData("XX10101423YYYYYYYYYYYYYYYY")]
    [InlineData("XX09999999XXXXXXXXXXYYYYYY")]
    [InlineData("00000000000000000000000000")]
    [InlineData("99999999999999999999999999")]
    public void IsValid_TwentySixDigitsXOrY_IsTrue(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(Encoding.ASCII.GetBytes(mask)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("XX10101423YYYYYYYYYYYYYYY")]
    [InlineData("XX10101423YYYYYYYYYYYYYYYYY")]
    [InlineData("")]
    [InlineData("xx10101423YYYYYYYYYYYYYYYY")]
    [InlineData("XX10101423YYYYYYYYYYYYYYYZ")]
    [InlineData("XX10101423YYYYYYYYYYYYYYY/")]
    [InlineData("XX10101423YYYYYYYYYYYYYYY:")]
    [InlineData("XX10101423 YYYYYYYYYYYYYYY")]
    public void IsValid_OtherText_IsFalse(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(Encoding.ASCII.GetBytes(mask)).ShouldBeFalse();
    }
}
