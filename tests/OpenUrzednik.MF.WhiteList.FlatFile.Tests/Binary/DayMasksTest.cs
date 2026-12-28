using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public class DayMasksTest
{
    public static TheoryData<string> ValidMasks => new()
    {
        "XX10101423YYYYYYYYYYYYYYYY",
        "XX09999999XXXXXXXXXXYYYYYY",
        "00000000000000000000000000",
        "99999999999999999999999999",
    };

    public static TheoryData<string> InvalidMasks => new()
    {
        "XX10101423YYYYYYYYYYYYYYY",
        "XX10101423YYYYYYYYYYYYYYYYY",
        "",
        "xx10101423YYYYYYYYYYYYYYYY",
        "XX10101423YYYYYYYYYYYYYYYZ",
        "XX10101423YYYYYYYYYYYYYYY/",
        "XX10101423YYYYYYYYYYYYYYY:",
        "XX10101423 YYYYYYYYYYYYYYY",
    };

    [Theory]
    [MemberData(nameof(ValidMasks))]
    public void IsValid_TwentySixDigitsXOrY_IsTrue(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(Encoding.ASCII.GetBytes(mask)).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(InvalidMasks))]
    public void IsValid_OtherText_IsFalse(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(Encoding.ASCII.GetBytes(mask)).ShouldBeFalse();
    }

    // The overload for the masks a hot store gives back as text: its own tests, so the -binary mutation shard kills its mutants
    // without the checks' and the verifier's tests (#555).
    [Theory]
    [MemberData(nameof(ValidMasks))]
    public void IsValid_Chars_TwentySixDigitsXOrY_IsTrue(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(mask.AsSpan()).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(InvalidMasks))]
    public void IsValid_Chars_OtherText_IsFalse(string mask)
    {
        // Act & Assert
        DayMasks.IsValid(mask.AsSpan()).ShouldBeFalse();
    }
}
