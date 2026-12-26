// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/EnumTests.cs
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/Common/tests/System/EnumTypes.cs
// .NET's tests of Enum.GetValues<TEnum>(), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/EnumTests.cs: GetValues_InvokeSimpleEnumEnum_ReturnsExpected and
// the GetValues_Invoke…Enum_ReturnsExpected tests of the integral underlying types, with the enums of that file). On net472 they run
// benchmarks/OpenUrzednik.Benchmarks/Polyfills/FrameworkPolyfills.cs (linked into this project), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Benchmarks.Tests;

public sealed partial class FrameworkPolyfillsTest
{
    [Fact]
    public void GetValues_SimpleEnum_ReturnsTheValuesInUnsignedOrder()
    {
        // Act
        var values = Enum.GetValues<TestEnums.SimpleEnum>();

        // Assert
        values.ShouldBe([TestEnums.SimpleEnum.Red, TestEnums.SimpleEnum.Blue, TestEnums.SimpleEnum.Green, TestEnums.SimpleEnum.Green_a, TestEnums.SimpleEnum.Green_b, TestEnums.SimpleEnum.B]);
        Enum.GetValues<TestEnums.SimpleEnum>().ShouldNotBeSameAs(values);
    }

    [Fact]
    public void GetValues_SByteEnum_ReturnsTheValuesInUnsignedOrder()
    {
        // Act
        var values = Enum.GetValues<TestEnums.SByteEnum>();

        // Assert
        values.ShouldBe([TestEnums.SByteEnum.One, TestEnums.SByteEnum.Two, TestEnums.SByteEnum.Max, TestEnums.SByteEnum.Min]);
    }

    [Fact]
    public void GetValues_ByteEnum_ReturnsTheValuesInOrder()
    {
        // Act
        var values = Enum.GetValues<TestEnums.ByteEnum>();

        // Assert
        values.ShouldBe([TestEnums.ByteEnum.Min, TestEnums.ByteEnum.One, TestEnums.ByteEnum.Two, TestEnums.ByteEnum.Max]);
    }

    [Fact]
    public void GetValues_Int32Enum_ReturnsTheValuesInUnsignedOrder()
    {
        // Act
        var values = Enum.GetValues<TestEnums.Int32Enum>();

        // Assert
        values.ShouldBe([TestEnums.Int32Enum.One, TestEnums.Int32Enum.Two, TestEnums.Int32Enum.Max, TestEnums.Int32Enum.Min]);
    }

    [Fact]
    public void GetValues_UInt64Enum_ReturnsTheValuesInOrder()
    {
        // Act
        var values = Enum.GetValues<TestEnums.UInt64Enum>();

        // Assert
        values.ShouldBe([TestEnums.UInt64Enum.Min, TestEnums.UInt64Enum.One, TestEnums.UInt64Enum.Two, TestEnums.UInt64Enum.Max]);
    }
}
