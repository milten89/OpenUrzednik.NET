// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentExceptionTests.cs
// .NET's tests of ArgumentException.ThrowIfNullOrWhiteSpace, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentExceptionTests.cs). On net472 they run
// src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ArgumentExceptionPolyfillTest
{
    private const string AllWhitespace = "\u0009\u000A\u000B\u000C\u000D\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000";

    [Theory]
    [InlineData(null)]
    [InlineData("something")]
    public void ThrowIfNullOrWhiteSpace_Null_ThrowsArgumentNullException(string? paramName)
    {
        // Act
        var exception = Should.Throw<ArgumentNullException>(() => ArgumentException.ThrowIfNullOrWhiteSpace(null, paramName));

        // Assert
        exception.ParamName.ShouldBe(paramName);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("", "something")]
    [InlineData(" ", "something")]
    [InlineData(AllWhitespace, "something")]
    public void ThrowIfNullOrWhiteSpace_EmptyOrWhiteSpace_ThrowsArgumentException(string argument, string? paramName)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrWhiteSpace(argument, paramName));

        // Assert
        exception.ShouldNotBeOfType<ArgumentNullException>();
        exception.ParamName.ShouldBe(paramName);
    }

    [Theory]
    [InlineData("a" + AllWhitespace)]
    [InlineData(AllWhitespace + "a")]
    [InlineData("\u0009\u000A\u000B\u000C\u000Da\u0020\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000")]
    public void ThrowIfNullOrWhiteSpace_NonWhiteSpaceCharacter_DoesNotThrow(string argument)
    {
        // Act & Assert
        Should.NotThrow(() => ArgumentException.ThrowIfNullOrWhiteSpace(argument, "something"));
    }

    [Fact]
    public void ThrowIfNullOrWhiteSpace_NoParamName_UsesTheArgumentExpression()
    {
        // Arrange
        string? someString = null;
        var empty = "";
        var whiteSpace = " ";

        // Act
        var nullException = Should.Throw<ArgumentNullException>(() => ArgumentException.ThrowIfNullOrWhiteSpace(someString));
        var emptyException = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrWhiteSpace(empty));
        var whiteSpaceException = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrWhiteSpace(whiteSpace));

        // Assert
        nullException.ParamName.ShouldBe(nameof(someString));
        emptyException.ParamName.ShouldBe(nameof(empty));
        whiteSpaceException.ParamName.ShouldBe(nameof(whiteSpace));
    }
}
