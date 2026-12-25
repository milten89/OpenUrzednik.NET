// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.Replace(string, string?, StringComparison), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs:
// Replace_StringComparison_TestData, Replace_StringComparison_NullOldValue_ThrowsArgumentException,
// Replace_StringComparison_EmptyOldValue_ThrowsArgumentException,
// Replace_StringComparison_WeightlessOldValue_WithOrdinalComparison_Succeeds and
// Replace_NoSuchStringComparison_ThrowsArgumentException). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), which supports the ordinal comparisons
// only (see its header): there the culture-sensitive rows check its NotSupportedException. On .NET they run the BCL's member.
using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    public static TheoryData<string, string, string?, StringComparison, string> ReplaceWithComparison
    {
        get
        {
            var data = new TheoryData<string, string, string?, StringComparison, string>();
            foreach (var comparison in new[] { StringComparison.CurrentCulture, StringComparison.CurrentCultureIgnoreCase, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase, StringComparison.InvariantCulture, StringComparison.InvariantCultureIgnoreCase })
            {
                var ignoreCase = comparison is StringComparison.CurrentCultureIgnoreCase or StringComparison.InvariantCultureIgnoreCase or StringComparison.OrdinalIgnoreCase;
                var ordinal = comparison is StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase;
                data.Add("abc", "abc", "def", comparison, "def");
                data.Add("abc", "ABC", "def", comparison, ignoreCase ? "def" : "abc");
                data.Add("abc", "abc", "", comparison, "");
                data.Add("abc", "b", "LONG", comparison, "aLONGc");
                data.Add("abc", "b", "d", comparison, "adc");
                data.Add("abc", "b", null, comparison, "ac");
                data.Add("abc", "abc" + "\u00AD", "def", comparison, ordinal ? "abc" : "def");
            }

            const string turkishSource = "\u0069\u0130";
            foreach (var comparison in new[] { StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase, StringComparison.InvariantCulture, StringComparison.InvariantCultureIgnoreCase })
            {
                data.Add(turkishSource, "\u0069", "a", comparison, "a\u0130");
                data.Add(turkishSource, "\u0130", "a", comparison, "\u0069a");
            }

            data.Add("", "x", "y", StringComparison.InvariantCulture, "");
            data.Add("", "\u200d", "y", StringComparison.InvariantCulture, "");
            data.Add("", "\0", "y", StringComparison.InvariantCulture, "");
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ReplaceWithComparison))]
    public void Replace_WithComparison_ReplacesEveryMatch(string original, string oldValue, string? newValue, StringComparison comparisonType, string expected)
    {
#if NET
        // Act
        var replaced = original.Replace(oldValue, newValue, comparisonType);

        // Assert
        replaced.ShouldBe(expected);
#else
        if (comparisonType is StringComparison.Ordinal or StringComparison.OrdinalIgnoreCase)
        {
            // Act
            var replaced = original.Replace(oldValue, newValue, comparisonType);

            // Assert
            replaced.ShouldBe(expected);
        }
        else
        {
            // Act & Assert
            Should.Throw<NotSupportedException>(() => original.Replace(oldValue, newValue, comparisonType));
        }
#endif
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture)]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    public void Replace_NullOldValue_ThrowsArgumentNullException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentNullException>(() => "abc".Replace(null!, "def", comparisonType));

        // Assert
        exception.ParamName.ShouldBe("oldValue");
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture)]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    public void Replace_EmptyOldValue_ThrowsArgumentException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => "abc".Replace("", "def", comparisonType));

        // Assert
        exception.ParamName.ShouldBe("oldValue");
    }

    [Theory]
    [InlineData(StringComparison.Ordinal)]
    [InlineData(StringComparison.OrdinalIgnoreCase)]
    public void Replace_WeightlessOldValueOrdinal_ReplacesIt(StringComparison comparisonType)
    {
        // Act
        var replaced = ("abc" + "\u200d").Replace("\u200d", "def", comparisonType);

        // Assert
        replaced.ShouldBe("abcdef");
    }

    [Theory]
    [InlineData(StringComparison.CurrentCulture - 1)]
    [InlineData(StringComparison.OrdinalIgnoreCase + 1)]
    public void Replace_UnknownComparison_ThrowsArgumentException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => "abc".Replace("abc", "def", comparisonType));

        // Assert
        exception.ParamName.ShouldBe("comparisonType");
    }

    [Fact]
    public void Replace_OrdinalIgnoreCaseNoMatch_ReturnsTheSameInstance()
    {
        // Arrange
        var original = "abc";

        // Act
        var replaced = original.Replace("x", "y", StringComparison.OrdinalIgnoreCase);

        // Assert
        replaced.ShouldBeSameAs(original);
    }
}
