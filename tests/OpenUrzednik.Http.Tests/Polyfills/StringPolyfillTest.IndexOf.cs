// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.IndexOf(char, StringComparison), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs: IndexOf_SingleLetter_StringComparison, the rows
// that search the whole string: the polyfill has no startIndex or count overload; the string.IndexOf(char, StringComparison) asserts of
// IndexOf_TurkishI_{Turkish,Invariant,EnglishUS}Culture_Char, IndexOf_EquivalentDiacritics_{EnglishUS,Invariant}Culture_Char and
// IndexOf_CyrillicE_{EnglishUS,Invariant}Culture_Char, without their span asserts, which test MemoryExtensions.IndexOf, and their
// token-less s.IndexOf(char), which netstandard2.0 has; and IndexOf_Invalid_Char).
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class StringPolyfillTest
{
    public static TheoryData<string, char, StringComparison, string?, int> IndexOfSingleLetter => new()
    {
        { "Hello", 'l', StringComparison.Ordinal, null, 2 },
        { "Hello", 'x', StringComparison.Ordinal, null, -1 },
        { "Hello", 'h', StringComparison.Ordinal, null, -1 },
        { "Hello", 'o', StringComparison.Ordinal, null, 4 },
        { "Hello", 'h', StringComparison.OrdinalIgnoreCase, null, 0 },
        { "HelLo", 'L', StringComparison.OrdinalIgnoreCase, null, 2 },
        { "HelLo", 'L', StringComparison.Ordinal, null, 3 },
        { "HelLo", '\0', StringComparison.Ordinal, null, -1 },
        { "!@#$%", '%', StringComparison.Ordinal, null, 4 },
        { "!@#$", '!', StringComparison.Ordinal, null, 0 },
        { "!@#$", '@', StringComparison.Ordinal, null, 1 },
        { "!@#$%", '%', StringComparison.OrdinalIgnoreCase, null, 4 },
        { "!@#$", '!', StringComparison.OrdinalIgnoreCase, null, 0 },
        { "!@#$", '@', StringComparison.OrdinalIgnoreCase, null, 1 },
        { "_____________\u807f", '\u007f', StringComparison.Ordinal, null, -1 },
        { "_____________\u807f__", '\u007f', StringComparison.Ordinal, null, -1 },
        { "_____________\u807f\u007f_", '\u007f', StringComparison.Ordinal, null, 14 },
        { "__\u807f_______________", '\u007f', StringComparison.Ordinal, null, -1 },
        { "__\u807f___\u007f___________", '\u007f', StringComparison.Ordinal, null, 6 },
        { "_____________\u807f", '\u007f', StringComparison.OrdinalIgnoreCase, null, -1 },
        { "_____________\u807f__", '\u007f', StringComparison.OrdinalIgnoreCase, null, -1 },
        { "_____________\u807f\u007f_", '\u007f', StringComparison.OrdinalIgnoreCase, null, 14 },
        { "__\u807f_______________", '\u007f', StringComparison.OrdinalIgnoreCase, null, -1 },
        { "__\u807f___\u007f___________", '\u007f', StringComparison.OrdinalIgnoreCase, null, 6 },
        { "abacus", 'a', StringComparison.OrdinalIgnoreCase, null, 0 },
        { "ü", 'Ü', StringComparison.Ordinal, null, -1 },
        { "ü", 'Ü', StringComparison.OrdinalIgnoreCase, null, 0 },
        { "ü", 'Ü', StringComparison.CurrentCulture, null, -1 },
        { "ü", 'Ü', StringComparison.CurrentCultureIgnoreCase, null, 0 },
        { "ü", 'Ü', StringComparison.InvariantCulture, null, -1 },
        { "ü", 'Ü', StringComparison.InvariantCultureIgnoreCase, null, 0 },
        { "ı", 'I', StringComparison.Ordinal, null, -1 },
        { "ı", 'I', StringComparison.OrdinalIgnoreCase, null, -1 },
        { "ı", 'I', StringComparison.CurrentCulture, null, -1 },
        { "ı", 'I', StringComparison.CurrentCultureIgnoreCase, null, -1 },
        { "ı", 'I', StringComparison.InvariantCulture, null, -1 },
        { "ı", 'I', StringComparison.InvariantCultureIgnoreCase, null, -1 },
        { "ı", 'I', StringComparison.Ordinal, "tr-TR", -1 },
        { "ı", 'I', StringComparison.OrdinalIgnoreCase, "tr-TR", -1 },
        { "ı", 'I', StringComparison.CurrentCulture, "tr-TR", -1 },
        { "ı", 'I', StringComparison.CurrentCultureIgnoreCase, "tr-TR", 0 },
        { "ı", 'I', StringComparison.InvariantCulture, "tr-TR", -1 },
        { "ı", 'I', StringComparison.InvariantCultureIgnoreCase, "tr-TR", -1 },
        { "", 'm', StringComparison.Ordinal, null, -1 },
        { "", 'm', StringComparison.OrdinalIgnoreCase, null, -1 },
    };

    [Theory]
    [MemberData(nameof(IndexOfSingleLetter))]
    public void IndexOf_CharWithComparison_FindsTheFirstMatch(string s, char target, StringComparison comparisonType, string? cultureName, int expected)
    {
        // Arrange
        using var culture = cultureName is null ? null : new CultureScope(cultureName);

        // Act
        var index = s.IndexOf(target, comparisonType);

        // Assert
        index.ShouldBe(expected);
    }

    // The culture tests' asserts: culture name ("" is the invariant culture), string, char, comparison, expected index.
    public static TheoryData<string, string, char, StringComparison, int> IndexOfInCulture => new()
    {
        // IndexOf_TurkishI_TurkishCulture_Char
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCulture, 19 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCultureIgnoreCase, 4 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.Ordinal, 19 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.OrdinalIgnoreCase, 19 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCulture, 10 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCultureIgnoreCase, 8 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.Ordinal, 10 },
        { "tr-TR", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.OrdinalIgnoreCase, 10 },

        // IndexOf_TurkishI_InvariantCulture_Char
        { "", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCulture, 19 },
        { "", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCultureIgnoreCase, 19 },
        { "", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCulture, 10 },
        { "", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCultureIgnoreCase, 10 },

        // IndexOf_TurkishI_EnglishUSCulture_Char
        { "en-US", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCulture, 19 },
        { "en-US", "Turkish I \u0131s TROUBL\u0130NG!", '\u0130', StringComparison.CurrentCultureIgnoreCase, 19 },
        { "en-US", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCulture, 10 },
        { "en-US", "Turkish I \u0131s TROUBL\u0130NG!", '\u0131', StringComparison.CurrentCultureIgnoreCase, 10 },

        // IndexOf_EquivalentDiacritics_EnglishUSCulture_Char
        { "en-US", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.CurrentCulture, 10 },
        { "en-US", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.CurrentCultureIgnoreCase, 8 },
        { "en-US", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.Ordinal, 10 },
        { "en-US", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.OrdinalIgnoreCase, 10 },

        // IndexOf_EquivalentDiacritics_InvariantCulture_Char (8 where globalization isn't invariant, as here)
        { "", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.CurrentCulture, 10 },
        { "", "Exhibit a\u0300\u00C0", '\u00C0', StringComparison.CurrentCultureIgnoreCase, 8 },

        // IndexOf_CyrillicE_EnglishUSCulture_Char
        { "en-US", "Foo\u0400Bar", '\u0400', StringComparison.CurrentCulture, 3 },
        { "en-US", "Foo\u0400Bar", '\u0400', StringComparison.CurrentCultureIgnoreCase, 3 },
        { "en-US", "Foo\u0400Bar", '\u0400', StringComparison.Ordinal, 3 },
        { "en-US", "Foo\u0400Bar", '\u0400', StringComparison.OrdinalIgnoreCase, 3 },

        // IndexOf_CyrillicE_InvariantCulture_Char
        { "", "Foo\u0400Bar", '\u0400', StringComparison.CurrentCulture, 3 },
        { "", "Foo\u0400Bar", '\u0400', StringComparison.CurrentCultureIgnoreCase, 3 },
    };

    [Theory]
    [MemberData(nameof(IndexOfInCulture))]
    public void IndexOf_CharInCulture_FindsTheFirstMatch(string cultureName, string s, char value, StringComparison comparisonType, int expected)
    {
        // Arrange
        using var culture = new CultureScope(cultureName);

        // Act
        var index = s.IndexOf(value, comparisonType);

        // Assert
        index.ShouldBe(expected);
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture - 1)]
    [InlineData(StringComparison.OrdinalIgnoreCase + 1)]
    public void IndexOf_CharWithUnknownComparison_ThrowsArgumentException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => "ab".IndexOf('a', comparisonType));

        // Assert
        exception.ParamName.ShouldBe("comparisonType");
    }
}
