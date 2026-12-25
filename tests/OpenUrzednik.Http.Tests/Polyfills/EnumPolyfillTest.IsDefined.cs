// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Tests/System/EnumTests.cs
// .NET's tests of Enum.IsDefined<TEnum>(TEnum), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Tests/System/EnumTests.cs: the enum-typed rows of
// IsDefined_Invoke*Enum_ReturnsExpected, one per underlying type, with the test enums' defined values). On net472 they run
// src/Polyfills/BclPolyfills.cs (through OpenUrzednik.Http.TestHost), on .NET the BCL's member.
using Shouldly;

namespace OpenUrzednik.Http.Tests.Polyfills;

public partial class EnumPolyfillTest
{
    [Fact]
    public void IsDefined_DefinedValue_ReturnsTrue()
    {
        // Act & Assert
        Enum.IsDefined(TestEnums.SByteEnum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.ByteEnum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.Int16Enum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.UInt16Enum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.SimpleEnum.Red).ShouldBeTrue();
        Enum.IsDefined(TestEnums.UInt32Enum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.Int64Enum.One).ShouldBeTrue();
        Enum.IsDefined(TestEnums.UInt64Enum.One).ShouldBeTrue();
    }

    [Fact]
    public void IsDefined_UndefinedValue_ReturnsFalse()
    {
        // Act & Assert
        Enum.IsDefined((TestEnums.SByteEnum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.ByteEnum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.Int16Enum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.UInt16Enum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.SimpleEnum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.UInt32Enum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.Int64Enum)99).ShouldBeFalse();
        Enum.IsDefined((TestEnums.UInt64Enum)99).ShouldBeFalse();
    }

    // .NET's test enums, with their names and underlying types.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = ".NET's test enums, as EnumTests declares them.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1028:Enum Storage should be Int32", Justification = "One enum per underlying type is what the tests cover.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = ".NET's test enums, as EnumTests names them.")]
    private static class TestEnums
    {
        internal enum SByteEnum : sbyte { Min = sbyte.MinValue, One = 1, Two = 2, Max = sbyte.MaxValue }

        internal enum ByteEnum : byte { Min = byte.MinValue, One = 1, Two = 2, Max = byte.MaxValue }

        internal enum Int16Enum : short { Min = short.MinValue, One = 1, Two = 2, Max = short.MaxValue }

        internal enum UInt16Enum : ushort { Min = ushort.MinValue, One = 1, Two = 2, Max = ushort.MaxValue }

        internal enum SimpleEnum { Red = 1, Blue = 2, Green = 3, B = 4 }

        internal enum UInt32Enum : uint { Min = uint.MinValue, One = 1, Two = 2, Max = uint.MaxValue }

        internal enum Int64Enum : long { Min = long.MinValue, One = 1, Two = 2, Max = long.MaxValue }

        internal enum UInt64Enum : ulong { Min = ulong.MinValue, One = 1, Two = 2, Max = ulong.MaxValue }
    }
}
