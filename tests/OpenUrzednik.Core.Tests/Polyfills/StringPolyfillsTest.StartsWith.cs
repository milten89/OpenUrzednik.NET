// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs
// .NET's tests of string.StartsWith(char), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/StringTests.cs: StartsWith_Char). On net472 they run
// tests/OpenUrzednik.TestCommon/Polyfills/StringPolyfills.cs, on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Core.Tests.Polyfills;

public partial class StringPolyfillsTest
{
    [Theory]
    [InlineData("Hello", 'H', true)]
    [InlineData("Hello", 'h', false)]
    [InlineData("H", 'H', true)]
    [InlineData("H", 'h', false)]
    [InlineData("Hello", 'e', false)]
    [InlineData("Hello", '\0', false)]
    [InlineData("", '\0', false)]
    [InlineData("\0", '\0', true)]
    [InlineData("", 'a', false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz", 'a', true)]
    public void StartsWith_Char_ReturnsWhetherTheFirstCharacterMatches(string s, char value, bool expected)
    {
        // Act
        var result = s.StartsWith(value);

        // Assert
        result.ShouldBe(expected);
    }
}
