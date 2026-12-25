// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.Contains(char, StringComparison), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs: Contains_Char_StringComparison,
// Contains_InvalidComparisonType_ThrowsArgumentOutOfRangeException). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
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
    [InlineData(StringComparison.CurrentCulture - 1)]
    [InlineData(StringComparison.OrdinalIgnoreCase + 1)]
    public void Contains_UnknownComparison_ThrowsArgumentException(StringComparison comparisonType)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => "ab".Contains('a', comparisonType));

        // Assert
        exception.ParamName.ShouldBe("comparisonType");
    }
}
