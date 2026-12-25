// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/Tests/System/StringTests.cs
// .NET's tests of string.Concat(ReadOnlySpan<char>, ReadOnlySpan<char>, ReadOnlySpan<char>), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs:
// Concat_Spans, with the three-value rows of src/libraries/Common/tests/Tests/System/StringTests.cs: Concat_Strings_2_3_4_TestData). On
// net472 they run the netstandard2.0 build's src/OpenUrzednik.Extensions.Logging/Polyfills/SpanPolyfills.cs, on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Extensions.Logging.Tests.Polyfills;

public partial class SpanPolyfillsTest
{
    [Theory]
    [InlineData("1", "2", "3", "123")]
    [InlineData(null, "1", "2", "12")]
    [InlineData("", "1", "2", "12")]
    [InlineData("1", null, "2", "12")]
    [InlineData("1", "", "2", "12")]
    [InlineData("1", "2", null, "12")]
    [InlineData("1", "2", "", "12")]
    [InlineData(null, "2", null, "2")]
    [InlineData("", "2", "", "2")]
    [InlineData(null, null, null, "")]
    [InlineData("", "", "", "")]
    public void Concat_ThreeSpans_JoinsThem(string? str0, string? str1, string? str2, string expected)
    {
        // Act
        var result = string.Concat(str0.AsSpan(), str1.AsSpan(), str2.AsSpan());

        // Assert
        result.ShouldBe(expected);
        if (result.Length == 0)
            result.ShouldBeSameAs(string.Empty);
    }
}
