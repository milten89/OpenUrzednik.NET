// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int32Tests.cs
// .NET's tests of int.TryParse(ReadOnlySpan<char>, NumberStyles, IFormatProvider?, out int), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int32Tests.cs: Parse_Valid_TestData with
// Parse_ValidWithOffsetCount_TestData's extra rows as Parse_Span_Valid runs them, Parse_Invalid_TestData as Parse_Span_Invalid runs it
// (without its null rows, which it skips for a span), and TryParse_InvalidNumberStyle_ThrowsArgumentException). On net472 they run
// src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/Int32Polyfills.cs, on .NET the BCL's member. Rows left out, each marked where it was:
// - BinaryNumber rows: the polyfill is dotnet/runtime's own downlevel copy (src/libraries/Common/src/Polyfills/Int32Polyfills.cs), which
//   parses with .NET Framework's int.TryParse(string, …); that parser has no AllowBinarySpecifier and throws ArgumentException for the
//   style. Parsing them would mean replacing runtime's downlevel copy with a port of CoreLib's number parser (Number.Parsing.cs) for a
//   style the package never uses (it parses with NumberStyles.None). The style checks of TryParse_InvalidNumberStyle stay, binary included.
// - " +123" with PositiveSign "\u00A0" and NegativeSign " +": .NET Framework's parser returns false (checked on net472), for the same
//   reason as the binary rows.
// - Whitespace between a sign or an opening parenthesis and the digits ("- 123", "~ 123", "( 123 )" …) and the longer of two
//   overlapping signs ("-+123" with NegativeSign "-+"): dotnet/runtime at this commit is .NET 11 development, and .NET 10 and .NET 8 (the
//   BCL this file's net10.0 and net8.0 builds test) refuse these rows too, as does .NET Framework.
// TryParse_EntryName_ReturnsTheDate is the project's own: the archive entry name the decoder parses.
using System.Globalization;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class Int32PolyfillsTest
{
    // NumberStyles.BinaryNumber is .NET 8+; its value, so the rows compile for .NET Framework too.
    private const NumberStyles BinaryNumber = (NumberStyles)0x403;

    // Parse_Valid_TestData as Parse_ValidWithOffsetCount_TestData runs it: value, offset, count, style, provider, expected.
    public static TheoryData<string, int, int, NumberStyles, IFormatProvider?, int> ValidSpans
    {
        get
        {
            var data = new TheoryData<string, int, int, NumberStyles, IFormatProvider?, int>();
            foreach (var (value, style, provider, expected) in ValidRows())
                data.Add(value, 0, value.Length, style, provider, expected);

            // None
            data.Add("2147483647", 1, 9, NumberStyles.None, null, 147483647);
            data.Add("2147483647", 1, 1, NumberStyles.None, null, 1);
            data.Add("123\0\0", 2, 2, NumberStyles.None, null, 3);

            // Hex
            data.Add("abc", 0, 1, NumberStyles.HexNumber, null, 0xa);
            data.Add("ABC", 1, 1, NumberStyles.HexNumber, null, 0xB);
            data.Add("FFFFFFFF", 6, 2, NumberStyles.HexNumber, null, 0xFF);

            // Exponent
            data.Add("1E2", 0, 1, NumberStyles.AllowExponent, null, 1);
            data.Add("1E+2", 3, 1, NumberStyles.AllowExponent, null, 2);
            data.Add("(1E2)", 1, 3, NumberStyles.AllowExponent | NumberStyles.AllowParentheses, null, 100);
            data.Add("-1E2", 1, 3, NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign, null, 100);
            return data;
        }
    }

    // Parse_Invalid_TestData as Parse_Span_Invalid runs it (without its null rows, which a span can't be).
    public static TheoryData<string, NumberStyles, IFormatProvider?> InvalidSpans
    {
        get
        {
            var data = new TheoryData<string, NumberStyles, IFormatProvider?>();
            foreach (var (value, style, provider) in InvalidRows())
                data.Add(value, style, provider);

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ValidSpans))]
    public void TryParse_ValidSpan_ReturnsTheValue(string value, int offset, int count, NumberStyles style, IFormatProvider? provider, int expected)
    {
        // Act
        var parsed = int.TryParse(value.AsSpan(offset, count), style, provider, out var result);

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
    [InlineData(BinaryNumber | NumberStyles.AllowParentheses)]
    [InlineData(NumberStyles.HexNumber | BinaryNumber)]
    [InlineData(unchecked((NumberStyles)0xFFFFFC00))]
    public void TryParse_InvalidNumberStyle_ThrowsArgumentException(NumberStyles style)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => int.TryParse("1".AsSpan(), style, null, out _));

        // Assert
        exception.ParamName.ShouldBe("style");
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidRows()
        => ValidDecimalRows().Concat(ValidHexAndBinaryRows()).Concat(ValidCurrencyAndLeadingSignRows()).Concat(ValidTrailingSignAndWhiteRows()).Concat(ValidOtherRows());

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidDecimalRows()
    {
        // None
        yield return ("0", NumberStyles.None, null, 0);
        yield return ("0000000000000000000000000000000000000000000000000000000000", NumberStyles.None, null, 0);
        yield return ("0000000000000000000000000000000000000000000000000000000001", NumberStyles.None, null, 1);
        yield return ("2147483647", NumberStyles.None, null, 2147483647);
        yield return ("02147483647", NumberStyles.None, null, 2147483647);
        yield return ("00000000000000000000000000000000000000000000000002147483647", NumberStyles.None, null, 2147483647);
        yield return ("123\0\0", NumberStyles.None, null, 123);

        // All lengths decimal
        foreach (var neg in new[] { false, true })
        {
            // runtime appends a digit per length; each length's string is a prefix of the full one (no concatenation in the loop).
            var digits = neg ? "-1234567890" : "1234567890";
            var signLength = neg ? 1 : 0;
            var result = 0;
            for (var i = 1; i <= 10; i++)
            {
                result = (result * 10) + (i % 10);
                yield return (digits.Substring(0, signLength + i), NumberStyles.Integer, null, neg ? result * -1 : result);
            }
        }
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidHexAndBinaryRows()
    {
        // All lengths hexadecimal
        {
            const string digits = "12345678";
            var result = 0;
            for (var i = 1; i <= 8; i++)
            {
                result = (result * 16) + (i % 16);
                yield return (digits.Substring(0, i), NumberStyles.HexNumber, null, result);
            }
        }

        // All lengths binary: left out (BinaryNumber, see the file header).

        // HexNumber
        yield return ("123", NumberStyles.HexNumber, null, 0x123);
        yield return ("abc", NumberStyles.HexNumber, null, 0xabc);
        yield return ("ABC", NumberStyles.HexNumber, null, 0xabc);
        yield return ("12", NumberStyles.HexNumber, null, 0x12);
        yield return ("80000000", NumberStyles.HexNumber, null, int.MinValue);
        yield return ("FFFFFFFF", NumberStyles.HexNumber, null, -1);

        // BinaryNumber: left out (see the file header).
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidCurrencyAndLeadingSignRows()
    {
        var samePositiveNegativeFormat = new NumberFormatInfo() { PositiveSign = "|", NegativeSign = "|" };
        var emptyPositiveFormat = new NumberFormatInfo() { PositiveSign = "" };
        var emptyNegativeFormat = new NumberFormatInfo() { NegativeSign = "" };
        // Currency
        var currencyFormat = new NumberFormatInfo() { CurrencySymbol = "$", CurrencyGroupSeparator = "|", NumberGroupSeparator = "/" };
        yield return ("$1|000", NumberStyles.Currency, currencyFormat, 1000);
        yield return ("$1000", NumberStyles.Currency, currencyFormat, 1000);
        yield return ("$   1000", NumberStyles.Currency, currencyFormat, 1000);
        yield return ("1000", NumberStyles.Currency, currencyFormat, 1000);
        yield return ("$(1000)", NumberStyles.Currency, currencyFormat, -1000);
        yield return ("($1000)", NumberStyles.Currency, currencyFormat, -1000);
        yield return ("$-1000", NumberStyles.Currency, currencyFormat, -1000);
        yield return ("-$1000", NumberStyles.Currency, currencyFormat, -1000);

        var emptyCurrencyFormat = new NumberFormatInfo() { CurrencySymbol = "" };
        yield return ("100", NumberStyles.Currency, emptyCurrencyFormat, 100);

        // If CurrencySymbol and Negative are the same, NegativeSign is preferred
        var sameCurrencyNegativeSignFormat = new NumberFormatInfo() { NegativeSign = "|", CurrencySymbol = "|" };
        yield return ("|1000", NumberStyles.AllowCurrencySymbol | NumberStyles.AllowLeadingSign, sameCurrencyNegativeSignFormat, -1000);

        // Any
        yield return ("123", NumberStyles.Any, null, 123);

        // AllowLeadingSign
        yield return ("-2147483648", NumberStyles.AllowLeadingSign, null, -2147483648);
        yield return ("-123", NumberStyles.AllowLeadingSign, null, -123);
        yield return ("+0", NumberStyles.AllowLeadingSign, null, 0);
        yield return ("-0", NumberStyles.AllowLeadingSign, null, 0);
        yield return ("+123", NumberStyles.AllowLeadingSign, null, 123);

        // If PositiveSign and NegativeSign are the same, PositiveSign is preferred
        yield return ("|123", NumberStyles.AllowLeadingSign, samePositiveNegativeFormat, 123);

        // When custom signs overlap, the longer sign is preferred. Left out: "-+123" with PositiveSign "-" and NegativeSign "-+" (-123), a
        // runtime change after .NET 10 (see the file header), and " +123" with PositiveSign "\u00A0" and NegativeSign " +" (-123), which
        // .NET Framework's parser refuses.
        yield return ("-+123", NumberStyles.AllowLeadingSign, new NumberFormatInfo { PositiveSign = "-+", NegativeSign = "-" }, 123);

        // Empty PositiveSign or NegativeSign
        yield return ("100", NumberStyles.AllowLeadingSign, emptyPositiveFormat, 100);
        yield return ("100", NumberStyles.AllowLeadingSign, emptyNegativeFormat, 100);
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidTrailingSignAndWhiteRows()
    {
        var samePositiveNegativeFormat = new NumberFormatInfo() { PositiveSign = "|", NegativeSign = "|" };
        var emptyPositiveFormat = new NumberFormatInfo() { PositiveSign = "" };
        var emptyNegativeFormat = new NumberFormatInfo() { NegativeSign = "" };
        // AllowTrailingSign
        yield return ("123", NumberStyles.AllowTrailingSign, null, 123);
        yield return ("123+", NumberStyles.AllowTrailingSign, null, 123);
        yield return ("123-", NumberStyles.AllowTrailingSign, null, -123);

        var whitespaceSignFormat = new NumberFormatInfo() { PositiveSign = " +", NegativeSign = " -" };
        yield return ("123 +", NumberStyles.AllowTrailingSign, whitespaceSignFormat, 123);
        yield return ("123 -", NumberStyles.AllowTrailingSign, whitespaceSignFormat, -123);
        yield return ("123 $", NumberStyles.AllowCurrencySymbol, new NumberFormatInfo() { CurrencySymbol = " $" }, 123);

        // If PositiveSign and NegativeSign are the same, PositiveSign is preferred
        yield return ("123|", NumberStyles.AllowTrailingSign, samePositiveNegativeFormat, 123);

        // Empty PositiveSign or NegativeSign
        yield return ("100", NumberStyles.AllowTrailingSign, emptyPositiveFormat, 100);
        yield return ("100", NumberStyles.AllowTrailingSign, emptyNegativeFormat, 100);

        // AllowLeadingWhite and AllowTrailingWhite
        yield return ("  123", NumberStyles.AllowLeadingWhite, null, 123);
        yield return ("  123  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 123);
        yield return ("123  ", NumberStyles.AllowTrailingWhite, null, 123);
        yield return ("123  \0\0", NumberStyles.AllowTrailingWhite, null, 123);
        yield return ("   2147483647   ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 2147483647);
        yield return ("   -2147483648   ", NumberStyles.Integer, null, -2147483648);
        foreach (var c in new[] { (char)0x9, (char)0xA, (char)0xB, (char)0xC, (char)0xD })
        {
            var cs = c.ToString();
            yield return (cs + cs + "123" + cs + cs, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 123);
        }

        yield return ("  0  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 0);
        yield return ("  000000000  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 0);

        // Whitespace between a leading sign and the digits: left out, a runtime change after .NET 10 (see the file header): the six rows
        // "- 123", "+ 123", "  -  123  " and the three customSigns rows ("~ 123", "++ 123" with NegativeSign "~", PositiveSign "++").
        // The row with NumberNegativePattern 2, which .NET 10 and .NET Framework accept too, stays.
        yield return ("- 123", NumberStyles.Number, new NumberFormatInfo() { NumberNegativePattern = 2 }, -123);
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider, int Expected)> ValidOtherRows()
    {
        // AllowThousands
        var thousandsFormat = new NumberFormatInfo() { NumberGroupSeparator = "|" };
        yield return ("1000", NumberStyles.AllowThousands, thousandsFormat, 1000);
        yield return ("1|0|0|0", NumberStyles.AllowThousands, thousandsFormat, 1000);
        yield return ("1|||", NumberStyles.AllowThousands, thousandsFormat, 1);

        var integerNumberSeparatorFormat = new NumberFormatInfo() { NumberGroupSeparator = "1" };
        yield return ("1111", NumberStyles.AllowThousands, integerNumberSeparatorFormat, 1111);

        // AllowExponent
        yield return ("1E2", NumberStyles.AllowExponent, null, 100);
        yield return ("1E+2", NumberStyles.AllowExponent, null, 100);
        yield return ("1e2", NumberStyles.AllowExponent, null, 100);
        yield return ("1E0", NumberStyles.AllowExponent, null, 1);
        yield return ("(1E2)", NumberStyles.AllowExponent | NumberStyles.AllowParentheses, null, -100);
        yield return ("-1E2", NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign, null, -100);

        var negativeFormat = new NumberFormatInfo() { PositiveSign = "|" };
        yield return ("1E|2", NumberStyles.AllowExponent, negativeFormat, 100);

        // AllowParentheses
        yield return ("123", NumberStyles.AllowParentheses, null, 123);
        yield return ("(123)", NumberStyles.AllowParentheses, null, -123);

        // Whitespace between an opening parenthesis and the digits ("(   123)", "( 123 )"): left out, a runtime change after .NET 10.

        // AllowDecimalPoint
        var decimalFormat = new NumberFormatInfo() { NumberDecimalSeparator = "|" };
        yield return ("67|", NumberStyles.AllowDecimalPoint, decimalFormat, 67);

        // NumberFormatInfo has a custom property with length > 1
        var integerCurrencyFormat = new NumberFormatInfo() { CurrencySymbol = "123" };
        yield return ("123123", NumberStyles.AllowCurrencySymbol, integerCurrencyFormat, 123);

        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { PositiveSign = "1" }, 23123);
        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { NegativeSign = "1" }, -23123);
        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { PositiveSign = "123" }, 123);
        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { NegativeSign = "123" }, -123);
        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { PositiveSign = "12312" }, 3);
        yield return ("123123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { NegativeSign = "12312" }, -3);

        // Test trailing zeros
        yield return ("3.00", NumberStyles.Number, CultureInfo.InvariantCulture, 3);
        yield return ("3.00000000", NumberStyles.Number, CultureInfo.InvariantCulture, 3);
        yield return ("3.000000000", NumberStyles.Number, CultureInfo.InvariantCulture, 3);
        yield return ("3.0000000000", NumberStyles.Number, CultureInfo.InvariantCulture, 3);
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidRows()
        => InvalidWhiteAndGarbageRows().Concat(InvalidStyleRows()).Concat(InvalidSignAndSymbolRows()).Concat(InvalidDecimalAndHexRangeRows()).Concat(InvalidBinaryRangeAndFractionRows());

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidWhiteAndGarbageRows()
    {
        // String contains is null, empty or enitrely whitespace.
        // BinaryNumber: left out of the styles (see the file header).
        foreach (var style in new[] { NumberStyles.Integer, NumberStyles.HexNumber, NumberStyles.Any })
        {
            yield return ("", style, null);
            yield return (" \t \n \r ", style, null);
            yield return ("   \0\0", style, null);
        }

        // Leading or trailing chars for which char.IsWhiteSpace is true but that's not valid for leading/trailing whitespace
        foreach (var c in new[] { "\x0085", "\x00A0", "\x1680", "\x2000", "\x2001", "\x2002", "\x2003", "\x2004", "\x2005", "\x2006", "\x2007", "\x2008", "\x2009", "\x200A", "\x2028", "\x2029", "\x202F", "\x205F", "\x3000" })
        {
            yield return (c + "123", NumberStyles.Integer, null);
            yield return ("123" + c, NumberStyles.Integer, null);
        }

        // String contains garbage
        // BinaryNumber: left out of the styles (see the file header).
        foreach (var style in new[] { NumberStyles.Integer, NumberStyles.HexNumber, NumberStyles.Any })
        {
            yield return ("Garbage", style, null);
            yield return ("g", style, null);
            yield return ("g1", style, null);
            yield return ("1g", style, null);
            yield return ("123g", style, null);
            yield return ("g123", style, null);
            yield return ("214748364g", style, null);
        }

        var whitespaceSignFormat = new NumberFormatInfo() { PositiveSign = " +", NegativeSign = " -" };
        yield return ("123 +,", NumberStyles.AllowTrailingSign, whitespaceSignFormat);
        yield return ("123 -+", NumberStyles.AllowTrailingSign, whitespaceSignFormat);
        yield return ("123 +k", NumberStyles.AllowTrailingSign, whitespaceSignFormat);
        yield return ("123 $,", NumberStyles.AllowCurrencySymbol, new NumberFormatInfo() { CurrencySymbol = " $" });

        // String has leading zeros
        yield return ("\0\0123", NumberStyles.Integer, null);
        yield return ("\0\0123", NumberStyles.Any, null);

        // String has internal zeros
        yield return ("1\023", NumberStyles.Integer, null);
        yield return ("1\023", NumberStyles.Any, null);

        // String has trailing zeros but with whitespace after
        yield return ("123\0\0   ", NumberStyles.Integer, null);
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidStyleRows()
    {
        // Integer doesn't allow hex, exponents, paretheses, currency, thousands, decimal
        yield return ("abc", NumberStyles.Integer, null);
        yield return ("1E23", NumberStyles.Integer, null);
        yield return ("(123)", NumberStyles.Integer, null);
        yield return (1000.ToString("C0", CultureInfo.CurrentCulture), NumberStyles.Integer, null);
        yield return (1000.ToString("N0", CultureInfo.CurrentCulture), NumberStyles.Integer, null);
        yield return (678.90.ToString("F2", CultureInfo.CurrentCulture), NumberStyles.Integer, null);

        // HexNumber
        yield return ("0xabc", NumberStyles.HexNumber, null);
        yield return ("&habc", NumberStyles.HexNumber, null);
        yield return ("G1", NumberStyles.HexNumber, null);
        yield return ("g1", NumberStyles.HexNumber, null);
        yield return ("+abc", NumberStyles.HexNumber, null);
        yield return ("-abc", NumberStyles.HexNumber, null);

        // BinaryNumber: left out (see the file header).

        // None doesn't allow hex or leading or trailing whitespace
        yield return ("abc", NumberStyles.None, null);
        yield return ("123   ", NumberStyles.None, null);
        yield return ("   123", NumberStyles.None, null);
        yield return ("  123  ", NumberStyles.None, null);

        // AllowLeadingSign
        yield return ("+", NumberStyles.AllowLeadingSign, null);
        yield return ("-", NumberStyles.AllowLeadingSign, null);
        yield return ("+-123", NumberStyles.AllowLeadingSign, null);
        yield return ("-+123", NumberStyles.AllowLeadingSign, null);
        yield return ("- 123", NumberStyles.AllowLeadingSign, null);
        yield return ("+ 123", NumberStyles.AllowLeadingSign, null);
        yield return ("-   ", NumberStyles.Integer, null);
        yield return ("(   123)", NumberStyles.AllowParentheses, null);

        // AllowTrailingSign
        yield return ("123-+", NumberStyles.AllowTrailingSign, null);
        yield return ("123+-", NumberStyles.AllowTrailingSign, null);
        yield return ("123 -", NumberStyles.AllowTrailingSign, null);
        yield return ("123 +", NumberStyles.AllowTrailingSign, null);
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidSignAndSymbolRows()
    {
        // Parentheses has priority over CurrencySymbol and PositiveSign
        var currencyNegativeParenthesesFormat = new NumberFormatInfo() { CurrencySymbol = "(", PositiveSign = "))" };
        yield return ("(100))", NumberStyles.AllowParentheses | NumberStyles.AllowCurrencySymbol | NumberStyles.AllowTrailingSign, currencyNegativeParenthesesFormat);

        // AllowTrailingSign and AllowLeadingSign
        yield return ("+123+", NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign, null);
        yield return ("+123-", NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign, null);
        yield return ("-123+", NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign, null);
        yield return ("-123-", NumberStyles.AllowLeadingSign | NumberStyles.AllowTrailingSign, null);

        // AllowLeadingSign and AllowParentheses
        yield return ("-(1000)", NumberStyles.AllowLeadingSign | NumberStyles.AllowParentheses, null);
        yield return ("(-1000)", NumberStyles.AllowLeadingSign | NumberStyles.AllowParentheses, null);

        // AllowLeadingWhite
        yield return ("1   ", NumberStyles.AllowLeadingWhite, null);
        yield return ("   1   ", NumberStyles.AllowLeadingWhite, null);

        // AllowTrailingWhite
        yield return ("   1       ", NumberStyles.AllowTrailingWhite, null);
        yield return ("   1", NumberStyles.AllowTrailingWhite, null);

        // AllowThousands
        yield return ("|||1", NumberStyles.AllowThousands, null);

        // AllowExponent
        yield return ("65E", NumberStyles.AllowExponent, null);
        yield return ("65E10", NumberStyles.AllowExponent, null);
        yield return ("65E+10", NumberStyles.AllowExponent, null);
        yield return ("65E-1", NumberStyles.AllowExponent, null);

        // AllowDecimalPoint
        var decimalFormat = new NumberFormatInfo() { NumberDecimalSeparator = "." };
        yield return ("67.9", NumberStyles.AllowDecimalPoint, decimalFormat);

        // Parsing integers doesn't allow NaN, PositiveInfinity or NegativeInfinity
        var doubleFormat = new NumberFormatInfo() { NaNSymbol = "NaN", PositiveInfinitySymbol = "Infinity", NegativeInfinitySymbol = "-Infinity" };
        yield return ("NaN", NumberStyles.Any, doubleFormat);
        yield return ("Infinity", NumberStyles.Any, doubleFormat);
        yield return ("-Infinity", NumberStyles.Any, doubleFormat);

        // Only has a leading sign
        yield return ("+", NumberStyles.AllowLeadingSign, null);
        yield return ("-", NumberStyles.AllowLeadingSign, null);
        yield return (" +", NumberStyles.Integer, null);
        yield return (" -", NumberStyles.Integer, null);
        yield return ("+ ", NumberStyles.Integer, null);
        yield return ("- ", NumberStyles.Integer, null);

        // NumberFormatInfo has a custom property with length > 1
        var integerCurrencyFormat = new NumberFormatInfo() { CurrencySymbol = "123" };
        yield return ("123", NumberStyles.AllowCurrencySymbol, integerCurrencyFormat);
        yield return ("123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { PositiveSign = "123" });
        yield return ("123", NumberStyles.AllowLeadingSign, new NumberFormatInfo() { NegativeSign = "123" });
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidDecimalAndHexRangeRows()
    {
        // Decimals not in range of Int32
        foreach (var s in new[]
        {
            "2147483648", "2147483650", "10000000000", "4294967296", "4294967300", "9223372036854775808", "9223372036854775810",
            "10000000000000000000", "18446744073709551616", "18446744073709551620", "100000000000000000000", "-2147483649", "-2147483650",
            "-10000000000", "-9223372036854775809", "-9223372036854775810", "-10000000000000000000",
            "100000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
            "-100000000000000000000000000000000000000000000000000000000000000000000000000000000000000",
        })
        {
            foreach (var styles in new[] { NumberStyles.Any, NumberStyles.Integer })
            {
                yield return (s, styles, null);
                yield return (s + "   ", styles, null);
                yield return (s + "   " + "\0\0\0", styles, null);
                yield return (s + "g", styles, null);
                yield return (s + "\0g", styles, null);
                yield return (s + " g", styles, null);
            }
        }

        // Hexadecimals not in range of Int32
        foreach (var s in new[] { "100000000", "FFFFFFFF0", "10000000000000000", "FFFFFFFFFFFFFFFF0", "100000000000000000000000000000000000000000000000000000000000000000000000000000000000000" })
        {
            yield return (s, NumberStyles.HexNumber, null);
            yield return (s + "   ", NumberStyles.HexNumber, null);
            yield return (s + "   " + "\0\0", NumberStyles.HexNumber, null);
            yield return (s + "g", NumberStyles.HexNumber, null);
            yield return (s + "\0g", NumberStyles.HexNumber, null);
            yield return (s + " g", NumberStyles.HexNumber, null);
        }
    }

    private static IEnumerable<(string Value, NumberStyles Style, IFormatProvider? Provider)> InvalidBinaryRangeAndFractionRows()
    {
        // Binary numbers not in range of Int32: left out (BinaryNumber, see the file header).

        yield return ("2147483649-", NumberStyles.AllowTrailingSign, null);
        yield return ("(2147483649)", NumberStyles.AllowParentheses, null);
        yield return ("2E10", NumberStyles.AllowExponent, null);

        // Test trailing non zeros
        foreach (var s in new[]
        {
            "-9223372036854775808.1", "-2147483648.1", "-32768.1", "-128.1", "127.1", "255.1", "32767.1", "65535.1", "2147483647.1",
            "4294967295.1", "9223372036854775807.1", "18446744073709551615.1", "-9223372036854775808.001", "-2147483648.001", "-32768.001",
            "-128.001", "127.001", "255.001", "32767.001", "65535.001", "2147483647.001", "4294967295.001", "9223372036854775807.001",
            "18446744073709551615.001", "3.001", "3.000000001", "3.0000000001", "3.00000000001", "3.100", "3.100000000", "3.1000000000",
            "3.10000000000", "2147483646.1",
        })
        {
            yield return (s, NumberStyles.Number, CultureInfo.InvariantCulture);
        }
    }
}
