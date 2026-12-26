// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Text/StringBuilderTests.cs
// .NET's tests of StringBuilder.Append(ReadOnlySpan<char>), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/Text/StringBuilderTests.cs: Append_CharSpan, and the
// MaxCapacity case of Append_CharArray_Invalid, which the span overload shares on .NET). On net472 they run the netstandard2.0
// build's src/OpenUrzednik.Extensions.Logging/Polyfills/SpanPolyfills.cs, on .NET the BCL's member.
using System.Text;

using Shouldly;

namespace OpenUrzednik.Extensions.Logging.Tests.Polyfills;

public partial class SpanPolyfillsTest
{
    [Theory]
    [InlineData("Hello", new char[] { 'a' }, "Helloa")]
    [InlineData("Hello", new char[] { 'b', 'c', 'd' }, "Hellobcd")]
    [InlineData("Hello", new char[] { 'b', '\0', 'd' }, "Hellob\0d")]
    [InlineData("", new char[] { 'e', 'f', 'g' }, "efg")]
    [InlineData("Hello", new char[0], "Hello")]
    public void Append_CharSpan_AppendsTheCharacters(string original, char[] value, string expected)
    {
        // Arrange
        var builder = new StringBuilder(original);

        // Act
        var result = builder.Append(new ReadOnlySpan<char>(value));

        // Assert
        result.ShouldBeSameAs(builder);
        builder.ToString().ShouldBe(expected);
    }

    [Fact]
    public void Append_BeyondMaxCapacity_ThrowsArgumentOutOfRange()
    {
        // Arrange
        var builder = new StringBuilder(0, 5).Append("Hello");

        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(() => builder.Append(new ReadOnlySpan<char>(['a'])));

        // Assert
        exception.ParamName.ShouldBe("valueCount");
        builder.ToString().ShouldBe("Hello");
    }

    [Fact]
    public void Append_EmptySpanAtMaxCapacity_DoesNotThrow()
    {
        // Arrange
        var builder = new StringBuilder(0, 5).Append("Hello");

        // Act
        builder.Append(ReadOnlySpan<char>.Empty);

        // Assert
        builder.ToString().ShouldBe("Hello");
    }
}
