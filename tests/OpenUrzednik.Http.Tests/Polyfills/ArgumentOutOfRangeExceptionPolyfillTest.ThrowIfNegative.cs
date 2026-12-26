// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentOutOfRangeExceptionTests.cs
// ArgumentOutOfRangeException.ThrowIfNegative: .NET's tests have no case of their own for it, so these follow its sibling
// GenericHelpers_ThrowIfNegativeZero_Throws, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentOutOfRangeExceptionTests.cs), for the int overload the
// polyfill has. On net472 they run src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ArgumentOutOfRangeExceptionPolyfillTest
{
    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ThrowIfNegative_NegativeValue_ThrowsWithTheValue(int value)
    {
        // Act
        var exception = Should.Throw<ArgumentOutOfRangeException>(() => ArgumentOutOfRangeException.ThrowIfNegative(value));

        // Assert
        exception.ParamName.ShouldBe(nameof(value));
        exception.ActualValue.ShouldBe(value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(int.MaxValue)]
    public void ThrowIfNegative_ZeroOrPositiveValue_DoesNotThrow(int value)
    {
        // Act & Assert
        Should.NotThrow(() => ArgumentOutOfRangeException.ThrowIfNegative(value));
    }
}
