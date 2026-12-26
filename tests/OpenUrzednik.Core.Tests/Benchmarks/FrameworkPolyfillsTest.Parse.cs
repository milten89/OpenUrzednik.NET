// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int64Tests.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/EnumTests.cs
// .NET's tests of long.Parse(ReadOnlySpan<char>, NumberStyles, IFormatProvider?) and Enum.Parse<TEnum>(string), ported from
// dotnet/runtime: src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Int64Tests.cs
// (Parse_Span_Valid with Parse_ValidWithOffsetCount_TestData, Parse_Span_Invalid, Parse_InvalidNumberStyle_ThrowsArgumentException) and
// EnumTests.cs (Parse with Parse_TestData, Parse_Invalid with Parse_Invalid_TestData). The long rows are those in the styles .NET
// Framework has: its parser has no BinaryNumber, so those rows run on .NET only (see the polyfill's header). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's members.
using System.Globalization;

using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    public static TheoryData<string, int, int, NumberStyles, IFormatProvider?, long> Int64ValidSpans
    {
        get
        {
            var data = new TheoryData<string, int, int, NumberStyles, IFormatProvider?, long>();
            void Add(string value, NumberStyles style, IFormatProvider? provider, long expected) => data.Add(value, 0, value.Length, style, provider, expected);

            Add("0", NumberStyles.None, null, 0);
            Add("0000000000000000000000000000000000000000000000000000000000", NumberStyles.None, null, 0);
            Add("2147483647", NumberStyles.None, null, 2147483647);
            Add("123\0\0", NumberStyles.None, null, 123);
            Add("1234567890", NumberStyles.Integer, null, 1234567890);
            Add("-1234567890", NumberStyles.Integer, null, -1234567890);
            Add("123", NumberStyles.HexNumber, null, 0x123);
            Add("abc", NumberStyles.HexNumber, null, 0xabc);
            Add("80000000", NumberStyles.HexNumber, null, 0x80000000);
            Add("FFFFFFFF", NumberStyles.HexNumber, null, 0xFFFFFFFF);
            Add("123", NumberStyles.Any, null, 123);
            Add("+123", NumberStyles.AllowLeadingSign, null, 123);
            Add("123-", NumberStyles.AllowTrailingSign, null, -123);
            Add("123 $", NumberStyles.AllowCurrencySymbol, new NumberFormatInfo() { CurrencySymbol = " $" }, 123);
            Add("  123  ", NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, null, 123);
            Add("(123)", NumberStyles.AllowParentheses, null, -123);
            Add("67|", NumberStyles.AllowDecimalPoint, new NumberFormatInfo() { NumberDecimalSeparator = "|" }, 67);
            Add("3.00", NumberStyles.Number, CultureInfo.InvariantCulture, 3);
#if NET
            Add("111111111111111111111111111111111111111111111111111111111111111", NumberStyles.BinaryNumber, null, long.MaxValue);
            Add("   1111111111111111111111111111111111111111111111111111111111111111  ", NumberStyles.BinaryNumber, null, -1L);
            data.Add("101010110101", 0, 8, NumberStyles.BinaryNumber, null, 0b10101011);
#endif

            data.Add("-9223372036854775808", 0, 19, NumberStyles.Integer, null, -922337203685477580);
            data.Add("09223372036854775807", 1, 19, NumberStyles.Integer, null, 9223372036854775807);
            data.Add("9223372036854775807", 0, 1, NumberStyles.Integer, null, 9);
            data.Add("ABC", 0, 2, NumberStyles.HexNumber, null, 0xAB);
            data.Add("(123)", 1, 3, NumberStyles.AllowParentheses, null, 123);
            data.Add("$1,000", 0, 2, NumberStyles.Currency, new NumberFormatInfo() { CurrencySymbol = "$" }, 1);
            return data;
        }
    }

    // Int64Tests' "all lengths" and boundary rows.
    public static TheoryData<string, int, int, NumberStyles, IFormatProvider?, long> Int64LengthAndBoundarySpans
    {
        get
        {
            var data = new TheoryData<string, int, int, NumberStyles, IFormatProvider?, long>();
            void Add(string value, NumberStyles style, IFormatProvider? provider, long expected) => data.Add(value, 0, value.Length, style, provider, expected);

            // All lengths decimal
            foreach (var neg in new[] { false, true })
            {
                // runtime appends a digit per length; each length's string is a prefix of the full one (no concatenation in the loop).
                var digits = neg ? "-1234567890123456789" : "1234567890123456789";
                var signLength = neg ? 1 : 0;
                long result = 0;
                for (var i = 1; i <= 19; i++)
                {
                    result = (result * 10) + (i % 10);
                    Add(digits.Substring(0, signLength + i), NumberStyles.Integer, null, neg ? result * -1 : result);
                }
            }

            // All lengths hexadecimal
            {
                const string digits = "123456789ABCDEF0";
                long result = 0;
                for (var i = 1; i <= 16; i++)
                {
                    result = (result * 16) + (i % 16);
                    Add(digits.Substring(0, i), NumberStyles.HexNumber, null, result);
                }
            }

            // And test boundary conditions for Int64
            Add("-9223372036854775808", NumberStyles.Integer, null, long.MinValue);
            Add("9223372036854775807", NumberStyles.Integer, null, long.MaxValue);
            Add("   -9223372036854775808   ", NumberStyles.Integer, null, long.MinValue);
            Add("   +9223372036854775807   ", NumberStyles.Integer, null, long.MaxValue);
            Add("7FFFFFFFFFFFFFFF", NumberStyles.HexNumber, null, long.MaxValue);
            Add("8000000000000000", NumberStyles.HexNumber, null, long.MinValue);
            Add("FFFFFFFFFFFFFFFF", NumberStyles.HexNumber, null, -1L);
            Add("   FFFFFFFFFFFFFFFF  ", NumberStyles.HexNumber, null, -1L);
            return data;
        }
    }

    public static TheoryData<string, NumberStyles, IFormatProvider?, Type> Int64InvalidSpans => new()
    {
        { "", NumberStyles.Integer, null, typeof(FormatException) },
        { " \t \n \r ", NumberStyles.Integer, null, typeof(FormatException) },
        { "Garbage", NumberStyles.Integer, null, typeof(FormatException) },
        { "123g", NumberStyles.Integer, null, typeof(FormatException) },
        { "\0\0123", NumberStyles.Integer, null, typeof(FormatException) },
        { "1E23", NumberStyles.Integer, null, typeof(FormatException) },
        { "(123)", NumberStyles.Integer, null, typeof(FormatException) },
        { "0xabc", NumberStyles.HexNumber, null, typeof(FormatException) },
        { "G1", NumberStyles.HexNumber, null, typeof(FormatException) },
        { "-abc", NumberStyles.HexNumber, null, typeof(FormatException) },
        { "   123", NumberStyles.None, null, typeof(FormatException) },
        { "+-123", NumberStyles.AllowLeadingSign, null, typeof(FormatException) },
        { "123 -", NumberStyles.AllowTrailingSign, null, typeof(FormatException) },
        { "-(1000)", NumberStyles.AllowLeadingSign | NumberStyles.AllowParentheses, null, typeof(FormatException) },
        { "9223372036854775808", NumberStyles.Integer, null, typeof(OverflowException) },
        { "-9223372036854775809", NumberStyles.Integer, null, typeof(OverflowException) },
        { "10000000000000000", NumberStyles.HexNumber, null, typeof(OverflowException) },
    };

    [Theory]
    [MemberData(nameof(Int64ValidSpans))]
    [MemberData(nameof(Int64LengthAndBoundarySpans))]
    public void Parse_Int64ValidSpan_ReturnsTheValue(string value, int offset, int count, NumberStyles style, IFormatProvider? provider, long expected)
    {
        // Act
        var result = long.Parse(value.AsSpan(offset, count), style, provider);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(Int64InvalidSpans))]
    public void Parse_Int64InvalidSpan_Throws(string value, NumberStyles style, IFormatProvider? provider, Type exceptionType)
    {
        // Act
        var exception = Record.Exception(() => long.Parse(value.AsSpan(), style, provider));

        // Assert
        exception.ShouldNotBeNull().GetType().ShouldBe(exceptionType);
    }

    [Theory]
    [InlineData(NumberStyles.HexNumber | NumberStyles.AllowParentheses)]
    [InlineData(unchecked((NumberStyles)0xFFFFFC00))]
    public void Parse_Int64InvalidNumberStyle_ThrowsArgumentException(NumberStyles style)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => long.Parse("1".AsSpan(), style, null));

        // Assert
        exception.ParamName.ShouldBe("style");
    }

    // The values of SimpleEnum (Red = 1, Blue = 2, Green = 3, B = 4): the enum is private to the class.
    public static TheoryData<string, int> SimpleEnumNames => new()
    {
        { "Red", 1 },
        { " Red", 1 },
        { "Red ", 1 },
        { "B", 4 },
        { "B,B", 4 },
        { " Red , Blue ", 1 | 2 },
        { "Blue,Red,Green", 1 | 2 | 3 },
        { "Blue,Red,Red,Red,Green", 1 | 2 | 3 },
        { "Red,Blue,   Green", 1 | 2 | 3 },
        { "1", 1 },
        { " 1 ", 1 },
        { "2", 2 },
        { "99", 99 },
        { "-42", -42 },
        { "   -42", -42 },
        { "   -42 ", -42 },
    };

    [Theory]
    [MemberData(nameof(SimpleEnumNames))]
    public void Parse_EnumNameOrValue_ReturnsTheValue(string value, int expected)
    {
        // Act
        var result = Enum.Parse<TestEnums.SimpleEnum>(value);

        // Assert
        result.ShouldBe((TestEnums.SimpleEnum)expected);
    }

    [Fact]
    public void Parse_EnumOfOtherUnderlyingTypes_ReturnsTheValue()
    {
        // Act
        var sbyteMin = Enum.Parse<TestEnums.SByteEnum>("Min");
        var byteMax = Enum.Parse<TestEnums.ByteEnum>(byte.MaxValue.ToString(CultureInfo.InvariantCulture));
        var int32Five = Enum.Parse<TestEnums.Int32Enum>("5");
        var uint64Max = Enum.Parse<TestEnums.UInt64Enum>(ulong.MaxValue.ToString(CultureInfo.InvariantCulture));

        // Assert
        sbyteMin.ShouldBe(TestEnums.SByteEnum.Min);
        byteMax.ShouldBe(TestEnums.ByteEnum.Max);
        int32Five.ShouldBe((TestEnums.Int32Enum)5);
        uint64Max.ShouldBe(TestEnums.UInt64Enum.Max);
    }

    [Fact]
    public void Parse_EnumNullValue_ThrowsArgumentNullException()
    {
        // Act
        var exception = Should.Throw<ArgumentNullException>(() => Enum.Parse<TestEnums.SimpleEnum>(null!));

        // Assert
        exception.ParamName.ShouldBe("value");
    }

    [Theory]
    [InlineData("")]
    [InlineData("    \t")]
    [InlineData(" red ")]
    [InlineData("Purple")]
    public void Parse_EnumInvalidValue_ThrowsArgumentException(string value)
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => Enum.Parse<TestEnums.SimpleEnum>(value));
    }

    [Fact]
    public void Parse_NonEnumType_ThrowsArgumentException()
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => Enum.Parse<int>("1"));
    }
}
