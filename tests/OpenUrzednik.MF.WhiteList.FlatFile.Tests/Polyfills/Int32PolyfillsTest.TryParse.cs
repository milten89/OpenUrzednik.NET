// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int32Tests.cs
// .NET's tests of int.TryParse(ReadOnlySpan<char>, NumberStyles, IFormatProvider?, out int), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int32Tests.cs: rows of
// Parse_Valid_TestData and Parse_Invalid_TestData as Parse_Span_Valid and Parse_Span_Invalid run them, and
// TryParse_InvalidNumberStyle_ThrowsArgumentException). The polyfill parses with .NET Framework's int.TryParse(string, …), as
// dotnet/runtime's own downlevel copy does, so the rows are those in the styles .NET Framework has (no BinaryNumber). On net472 they
// run src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/Int32Polyfills.cs, on .NET the BCL's member. TryParse_EntryName_ReturnsTheDate
// is the project's own: the archive entry name the decoder parses.
using System.Globalization;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class Int32PolyfillsTest
{
    public static TheoryData<string, NumberStyles, IFormatProvider?, int> ValidSpans => new()
    {
        { "0", NumberStyles.None, null, 0 },
        { "0000000000000000000000000000000000000000000000000000000000", NumberStyles.None, null, 0 },
        { "0000000000000000000000000000000000000000000000000000000001", NumberStyles.None, null, 1 },
        { "2147483647", NumberStyles.None, null, 2147483647 },
        { "02147483647", NumberStyles.None, null, 2147483647 },
        { "00000000000000000000000000000000000000000000000002147483647", NumberStyles.None, null, 2147483647 },
        { "123\0\0", NumberStyles.None, null, 123 },
        { "1234567890", NumberStyles.Integer, null, 1234567890 },
        { "-1234567890", NumberStyles.Integer, null, -1234567890 },
        { "123", NumberStyles.HexNumber, null, 0x123 },
        { "abc", NumberStyles.HexNumber, null, 0xabc },
        { "ABC", NumberStyles.HexNumber, null, 0xabc },
        { "12", NumberStyles.HexNumber, null, 0x12 },
        { "80000000", NumberStyles.HexNumber, null, int.MinValue },
        { "FFFFFFFF", NumberStyles.HexNumber, null, -1 },
        { "123", NumberStyles.Any, null, 123 },
        { "-2147483648", NumberStyles.AllowLeadingSign, null, -2147483648 },
        { "-123", NumberStyles.AllowLeadingSign, null, -123 },
        { "+0", NumberStyles.AllowLeadingSign, null, 0 },
        { "-0", NumberStyles.AllowLeadingSign, null, 0 },
        { "+123", NumberStyles.AllowLeadingSign, null, 123 },
        { "123", NumberStyles.AllowTrailingSign, null, 123 },
        { "123+", NumberStyles.AllowTrailingSign, null, 123 },
        { "123-", NumberStyles.AllowTrailingSign, null, -123 },
        { "123 $", NumberStyles.AllowCurrencySymbol, new NumberFormatInfo() { CurrencySymbol = " $" }, 123 },
        { "  123", NumberStyles.AllowLeadingWhite, null, 123 },
        { "  123  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 123 },
        { "123  ", NumberStyles.AllowTrailingWhite, null, 123 },
        { "123  \0\0", NumberStyles.AllowTrailingWhite, null, 123 },
        { "   2147483647   ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 2147483647 },
        { "   -2147483648   ", NumberStyles.Integer, null, -2147483648 },
        { "  0  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 0 },
        { "123", NumberStyles.AllowParentheses, null, 123 },
        { "(123)", NumberStyles.AllowParentheses, null, -123 },
        { "67|", NumberStyles.AllowDecimalPoint, new NumberFormatInfo() { NumberDecimalSeparator = "|" }, 67 },
        { "123123", NumberStyles.AllowCurrencySymbol, new NumberFormatInfo() { CurrencySymbol = "123" }, 123 },
        { "3.00", NumberStyles.Number, CultureInfo.InvariantCulture, 3 },
        { "3.0000000000", NumberStyles.Number, CultureInfo.InvariantCulture, 3 },
        { "1E2", NumberStyles.AllowExponent, null, 100 },
        { "1E+2", NumberStyles.AllowExponent, null, 100 },
        { "1e2", NumberStyles.AllowExponent, null, 100 },
        { "1E0", NumberStyles.AllowExponent, null, 1 },
        { "(1E2)", NumberStyles.AllowExponent | NumberStyles.AllowParentheses, null, -100 },
        { "-1E2", NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign, null, -100 },
        { "1E|2", NumberStyles.AllowExponent, new NumberFormatInfo() { PositiveSign = "|" }, 100 },
    };

    public static TheoryData<string, NumberStyles, IFormatProvider?> InvalidSpans => new()
    {
        { "", NumberStyles.Integer, null },
        { " \t \n \r ", NumberStyles.Integer, null },
        { "Garbage", NumberStyles.Integer, null },
        { "g", NumberStyles.Integer, null },
        { "123g", NumberStyles.Integer, null },
        { "214748364g", NumberStyles.Integer, null },
        { "\0\0123", NumberStyles.Integer, null },
        { "1\023", NumberStyles.Integer, null },
        { "123\0\0   ", NumberStyles.Integer, null },
        { "abc", NumberStyles.Integer, null },
        { "1E23", NumberStyles.Integer, null },
        { "(123)", NumberStyles.Integer, null },
        { "0xabc", NumberStyles.HexNumber, null },
        { "&habc", NumberStyles.HexNumber, null },
        { "G1", NumberStyles.HexNumber, null },
        { "+abc", NumberStyles.HexNumber, null },
        { "-abc", NumberStyles.HexNumber, null },
        { "abc", NumberStyles.None, null },
        { "123   ", NumberStyles.None, null },
        { "   123", NumberStyles.None, null },
        { "+", NumberStyles.AllowLeadingSign, null },
        { "-", NumberStyles.AllowLeadingSign, null },
        { "+-123", NumberStyles.AllowLeadingSign, null },
        { "-+123", NumberStyles.AllowLeadingSign, null },
        { "- 123", NumberStyles.AllowLeadingSign, null },
        { "123-+", NumberStyles.AllowTrailingSign, null },
        { "123 -", NumberStyles.AllowTrailingSign, null },
        { "+123+", NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign, null },
        { "-(1000)", NumberStyles.AllowLeadingSign | NumberStyles.AllowParentheses, null },
        { "1   ", NumberStyles.AllowLeadingWhite, null },
        { "   1", NumberStyles.AllowTrailingWhite, null },
        { "2147483648", NumberStyles.Integer, null },
        { "-2147483649", NumberStyles.Integer, null },
        { "100000000", NumberStyles.HexNumber, null },
        { "65E", NumberStyles.AllowExponent, null },
        { "65E10", NumberStyles.AllowExponent, null },
        { "65E+10", NumberStyles.AllowExponent, null },
        { "65E-1", NumberStyles.AllowExponent, null },
    };

    [Theory]
    [MemberData(nameof(ValidSpans))]
    public void TryParse_ValidSpan_ReturnsTheValue(string value, NumberStyles style, IFormatProvider? provider, int expected)
    {
        // Act
        var parsed = int.TryParse(value.AsSpan(), style, provider, out var result);

        // Assert
        parsed.ShouldBeTrue();
        result.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(InvalidSpans))]
    public void TryParse_InvalidSpan_ReturnsFalseAndZero(string value, NumberStyles style, IFormatProvider? provider)
    {
        // Act
        var parsed = int.TryParse(value.AsSpan(), style, provider, out var result);

        // Assert
        parsed.ShouldBeFalse();
        result.ShouldBe(0);
    }

    // The project's own row, not runtime's: the date an archive entry's name carries (yyyyMMdd), parsed as the decoder parses it.
    [Fact]
    public void TryParse_EntryName_ReturnsTheDate()
    {
        // Act
        var parsed = int.TryParse("20261225".AsSpan(), NumberStyles.None, CultureInfo.InvariantCulture, out var result);

        // Assert
        parsed.ShouldBeTrue();
        result.ShouldBe(20261225);
    }

    [Theory]
    [InlineData(NumberStyles.HexNumber | NumberStyles.AllowParentheses)]
    [InlineData(unchecked((NumberStyles)0xFFFFFC00))]
    public void TryParse_InvalidNumberStyle_ThrowsArgumentException(NumberStyles style)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => int.TryParse("1".AsSpan(), style, null, out _));

        // Assert
        exception.ParamName.ShouldBe("style");
    }
}
