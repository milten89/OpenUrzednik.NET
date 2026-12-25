// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Extensions.Tests/System/Convert.ToHexString.cs
// .NET's tests of Convert.ToHexStringLower(ReadOnlySpan<byte>), ported from dotnet/runtime
// (src/libraries/System.Runtime/tests/System.Runtime.Extensions.Tests/System/Convert.ToHexString.cs: KnownByteSequenceLower,
// CompleteValueRangeLower and ZeroLength), with the checksum errors' cases. On net472 and net8.0 they run
// src/OpenUrzednik.MF.WhiteList.FlatFile/Polyfills/ConvertPolyfills.cs, on net10.0 the BCL's member.
using System.Text;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class ConvertPolyfillsTest
{
    [Fact]
    public void ToHexStringLower_KnownByteSequence_IsLowercaseHex()
    {
        // Act
        var text = Convert.ToHexStringLower(new byte[] { 0x00, 0x01, 0x02, 0xFD, 0xFE, 0xFF });

        // Assert
        text.ShouldBe("000102fdfeff");
    }

    [Fact]
    public void ToHexStringLower_CompleteValueRange_IsLowercaseHex()
    {
        // Arrange
        var values = new byte[256];
        var expected = new StringBuilder(512);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (byte)i;
            expected.Append(i.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        // Act
        var text = Convert.ToHexStringLower(values);

        // Assert
        text.ShouldBe(expected.ToString());
    }

    [Fact]
    public void ToHexStringLower_EveryNibble_IsLowercaseHex()
    {
        // Act
        var text = Convert.ToHexStringLower([0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0x9A, 0x00, 0xFF]);

        // Assert
        text.ShouldBe("0123456789abcdef9a00ff");
    }

    [Fact]
    public void ToHexStringLower_Empty_ReturnsTheEmptyString()
    {
        // Act
        var text = Convert.ToHexStringLower(ReadOnlySpan<byte>.Empty);

        // Assert
        text.ShouldBeSameAs(string.Empty);
    }
}
