// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentNullExceptionTests.cs
// .NET's tests of ArgumentNullException.ThrowIfNull(object?, string?), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentNullExceptionTests.cs; the pointer overload has no polyfill).
// On net472 they run src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ArgumentNullExceptionPolyfillTest
{
    [Fact]
    public void ThrowIfNull_NonNullArgument_DoesNotThrow()
    {
        foreach (var argument in new object?[] { new object(), "", "argument" })
        {
            // Act & Assert
            Should.NotThrow(() => ArgumentNullException.ThrowIfNull(argument));
            Should.NotThrow(() => ArgumentNullException.ThrowIfNull(argument, "paramName"));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("name")]
    public void ThrowIfNull_NullArgument_ThrowsWithTheParamName(string? paramName)
    {
        // Arrange
        object? argument = null;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => ArgumentNullException.ThrowIfNull(argument, paramName));

        // Assert
        exception.ParamName.ShouldBe(paramName);
    }

    [Fact]
    public void ThrowIfNull_NoParamName_UsesTheArgumentExpression()
    {
        // Arrange
        object? someObject = null;

        // Act
        var exception = Should.Throw<ArgumentNullException>(() => ArgumentNullException.ThrowIfNull(someObject));

        // Assert
        exception.ParamName.ShouldBe(nameof(someObject));
    }
}
