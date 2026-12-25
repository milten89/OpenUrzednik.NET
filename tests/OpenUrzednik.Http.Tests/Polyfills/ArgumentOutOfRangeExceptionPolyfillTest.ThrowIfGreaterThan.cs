// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentOutOfRangeExceptionTests.cs
// .NET's tests of ArgumentOutOfRangeException.ThrowIfGreaterThan, ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/ArgumentOutOfRangeExceptionTests.cs:
// GenericHelpers_ThrowIfGreaterThan_Throws). On net472 they run src/Polyfills/ThrowHelpers.cs (through OpenUrzednik.Http.TestHost),
// on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class ArgumentOutOfRangeExceptionPolyfillTest
{
    private const string HelpersParamName = "value";

    [Fact]
    public void ThrowIfGreaterThan_GreaterValue_ThrowsWithTheValue()
    {
        // Act
        var intException = Should.Throw<ArgumentOutOfRangeException>(GreaterThanHelper(1, 0));
        var uintException = Should.Throw<ArgumentOutOfRangeException>(GreaterThanHelper(1u, 0u));
        var doubleException = Should.Throw<ArgumentOutOfRangeException>(GreaterThanHelper(1.000000001, 1));
        var floatException = Should.Throw<ArgumentOutOfRangeException>(GreaterThanHelper(1.00001f, 1));

        // Assert
        intException.ParamName.ShouldBe(HelpersParamName);
        intException.ActualValue.ShouldBe(1);
        uintException.ParamName.ShouldBe(HelpersParamName);
        uintException.ActualValue.ShouldBe(1u);
        doubleException.ParamName.ShouldBe(HelpersParamName);
        doubleException.ActualValue.ShouldBe(1.000000001);
        floatException.ParamName.ShouldBe(HelpersParamName);
        floatException.ActualValue.ShouldBe(1.00001f);
    }

    [Fact]
    public void ThrowIfGreaterThan_SmallerValue_DoesNotThrow()
    {
        // Act & Assert
        Should.NotThrow(GreaterThanHelper(1, 2));
    }

    private static Action GreaterThanHelper<T>(T value, T other)
        where T : IComparable<T>
        => () => ArgumentOutOfRangeException.ThrowIfGreaterThan(value, other);
}
