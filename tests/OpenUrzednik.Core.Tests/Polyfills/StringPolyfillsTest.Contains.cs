// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.Contains(char, StringComparison) and string.Contains(string, StringComparison), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs:
// Contains_Char_StringComparison, Contains_String_StringComparison_TestData,
// Contains_NullValue_WithComparisonType_ThrowsArgumentNullException and
// Contains_InvalidComparisonType_ThrowsArgumentOutOfRangeException). On net472 they run
// tests/OpenUrzednik.TestCommon/Polyfills/StringPolyfills.cs, on .NET the BCL's members.
using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class StringPolyfillsTest
{
    private const string SoftHyphen = "\u00AD";

    public static TheoryData<string, char, StringComparison, bool> ContainsChar => new()
    {
        { "Hello", 'H', StringComparison.CurrentCulture, true },
        { "Hello", 'Z', StringComparison.CurrentCulture, false },
        { "Hello", 'e', StringComparison.CurrentCulture, true },
        { "Hello", 'E', StringComparison.CurrentCulture, false },
        { "", 'H', StringComparison.CurrentCulture, false },
        { "", '\u0301', StringComparison.CurrentCulture, false },
        { "Hello", 'H', StringComparison.CurrentCultureIgnoreCase, true },
        { "Hello", 'Z', StringComparison.CurrentCultureIgnoreCase, false },
        { "Hello", 'e', StringComparison.CurrentCultureIgnoreCase, true },
        { "Hello", 'E', StringComparison.CurrentCultureIgnoreCase, true },
        { "", 'H', StringComparison.CurrentCultureIgnoreCase, false },
        { "Hello", 'H', StringComparison.InvariantCulture, true },
        { "Hello", 'Z', StringComparison.InvariantCulture, false },
        { "Hello", 'e', StringComparison.InvariantCulture, true },
        { "Hello", 'E', StringComparison.InvariantCulture, false },
        { "", 'H', StringComparison.InvariantCulture, false },
        { "Hello", 'H', StringComparison.InvariantCultureIgnoreCase, true },
        { "Hello", 'Z', StringComparison.InvariantCultureIgnoreCase, false },
        { "Hello", 'e', StringComparison.InvariantCultureIgnoreCase, true },
        { "Hello", 'E', StringComparison.InvariantCultureIgnoreCase, true },
        { "", 'H', StringComparison.InvariantCultureIgnoreCase, false },
        { "Hello", 'H', StringComparison.Ordinal, true },
        { "Hello", 'Z', StringComparison.Ordinal, false },
        { "Hello", 'e', StringComparison.Ordinal, true },
        { "Hello", 'E', StringComparison.Ordinal, false },
        { "", 'H', StringComparison.Ordinal, false },
        { "Hello", 'H', StringComparison.OrdinalIgnoreCase, true },
        { "Hello", 'Z', StringComparison.OrdinalIgnoreCase, false },
        { "Hello", 'e', StringComparison.OrdinalIgnoreCase, true },
        { "Hello", 'E', StringComparison.OrdinalIgnoreCase, true },
        { "", 'H', StringComparison.OrdinalIgnoreCase, false },
    };

    public static TheoryData<string, string, StringComparison, bool> ContainsString
    {
        get
        {
            var data = new TheoryData<string, string, StringComparison, bool>();
            foreach (var comparison in new[] { StringComparison.CurrentCulture, StringComparison.CurrentCultureIgnoreCase, StringComparison.InvariantCulture, StringComparison.InvariantCultureIgnoreCase, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase })
            {
                var ignoreCase = comparison is StringComparison.CurrentCultureIgnoreCase or StringComparison.InvariantCultureIgnoreCase or StringComparison.OrdinalIgnoreCase;
                var ordinal = comparison is StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase;
                data.Add("Hello", "ello", comparison, true);
                data.Add("Hello", "ELL", comparison, ignoreCase);
                data.Add("Hello", "ElLo", comparison, ignoreCase);
                data.Add("Hello", "Larger Hello", comparison, false);
                data.Add("Hello", "Goodbye", comparison, false);
                data.Add("", "", comparison, true);
                data.Add("", "hello", comparison, false);
                data.Add("Hello", "", comparison, true);
                data.Add("Hello", "ell" + SoftHyphen, comparison, !ordinal);
                data.Add("Hello", "Ell" + SoftHyphen, comparison, !ordinal && ignoreCase);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ContainsChar))]
    public void Contains_CharWithComparison_ReturnsWhetherItOccurs(string s, char value, StringComparison comparisonType, bool expected)
    {
        // Act
        var result = s.Contains(value, comparisonType);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(ContainsString))]
    public void Contains_StringWithComparison_ReturnsWhetherItOccurs(string s, string value, StringComparison comparisonType, bool expected)
    {
        // Act
        var result = s.Contains(value, comparisonType);

        // Assert
        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture)]
    [InlineData(StringComparison.CurrentCultureIgnoreCase)]
    [InlineData(StringComparison.InvariantCulture)]
    [InlineData(StringComparison.InvariantCultureIgnoreCase)]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    public void Contains_NullValue_ThrowsArgumentNullException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentNullException>(() => "foo".Contains(null!, comparisonType));

        // Assert
        exception.ParamName.ShouldBe("value");
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture - 1)]
    [InlineData(StringComparison.OrdinalIgnoreCase + 1)]
    public void Contains_UnknownComparison_ThrowsArgumentException(StringComparison comparisonType)
    {
        // Act
        var stringException = Should.Throw<ArgumentException>(() => "abc".Contains("ab", comparisonType));
        var charException = Should.Throw<ArgumentException>(() => "ab".Contains('a', comparisonType));

        // Assert
        stringException.ParamName.ShouldBe("comparisonType");
        charException.ParamName.ShouldBe("comparisonType");
    }
}
