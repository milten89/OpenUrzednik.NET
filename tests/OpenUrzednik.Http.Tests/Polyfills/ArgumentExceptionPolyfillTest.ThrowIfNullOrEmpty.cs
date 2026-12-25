// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentExceptionTests.cs
// .NET's tests of ArgumentException.ThrowIfNullOrEmpty, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentExceptionTests.cs). On net472 they run
// src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ArgumentExceptionPolyfillTest
{
    [Theory]
    [InlineData(null)]
    [InlineData("something")]
    public void ThrowIfNullOrEmpty_Null_ThrowsArgumentNullException(string? paramName)
    {
        // Act
        var exception = Should.Throw<ArgumentNullException>(() => ArgumentException.ThrowIfNullOrEmpty(null, paramName));

        // Assert
        exception.ParamName.ShouldBe(paramName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("something")]
    public void ThrowIfNullOrEmpty_Empty_ThrowsArgumentException(string? paramName)
    {
        // Act
        var exception = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrEmpty("", paramName));

        // Assert
        exception.ShouldNotBeOfType<ArgumentNullException>();
        exception.ParamName.ShouldBe(paramName);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("abc")]
    public void ThrowIfNullOrEmpty_NonEmpty_DoesNotThrow(string argument)
    {
        // Act & Assert
        Should.NotThrow(() => ArgumentException.ThrowIfNullOrEmpty(argument));
        Should.NotThrow(() => ArgumentException.ThrowIfNullOrEmpty(argument, "something"));
    }

    [Fact]
    public void ThrowIfNullOrEmpty_NoParamName_UsesTheArgumentExpression()
    {
        // Arrange
        string? someString = null;
        var empty = "";

        // Act
        var nullException = Should.Throw<ArgumentNullException>(() => ArgumentException.ThrowIfNullOrEmpty(someString));
        var emptyException = Should.Throw<ArgumentException>(() => ArgumentException.ThrowIfNullOrEmpty(empty));

        // Assert
        nullException.ParamName.ShouldBe(nameof(someString));
        emptyException.ParamName.ShouldBe(nameof(empty));
    }
}
