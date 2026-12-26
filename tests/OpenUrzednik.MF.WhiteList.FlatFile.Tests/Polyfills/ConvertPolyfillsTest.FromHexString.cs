// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Source: dotnet/runtime@ba7e71b3cf9c1489c4fe0d96563e12be3312be7e src/libraries/System.Runtime/tests/System.Runtime.Extensions.Tests/System/Convert.FromHexString.cs
// .NET's tests of Convert.FromHexString(ReadOnlySpan<byte>, Span<byte>, out int, out int), ported from dotnet/runtime
// 
// (src/libraries/System.Runtime/tests/System.Runtime.Extensions.Tests/System/Convert.FromHexString.cs: the UTF-8 parts of
// KnownByteSequence, CompleteValueRange, InvalidInputString_FormatException_Or_FalseResult, ZeroLength, TooShortDestination,
// TooLongDestination, ExactDestination, ExactDestination_TrailingCharacter and NeedMoreData_OrFormatException; the random data of the
// last two comes from RandomNumberGenerator, as there).
using System.Buffers;
using System.Text;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

public partial class ConvertPolyfillsTest
{
    [Theory]
    [InlineData("000102FDFEFF")]
    [InlineData("000102fdfeff")]
    [InlineData("000102fDfEfF")]
    [InlineData("000102FdFeFf")]
    [InlineData("000102FDfeFF")]
    public void FromHexString_KnownByteSequence_DecodesIt(string value)
    {
        // Arrange
        var utf8 = Encoding.UTF8.GetBytes(value);
        var destination = new byte[utf8.Length / 2];

        // Act
        var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.Done);
        consumed.ShouldBe(utf8.Length);
        written.ShouldBe(6);
        destination.ShouldBe(new byte[] { 0x00, 0x01, 0x02, 0xFD, 0xFE, 0xFF });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FromHexString_CompleteValueRange_DecodesEveryByte(bool lowercase)
    {
        // Arrange
        var values = new byte[256];
        var hex = new StringBuilder(512);
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (byte)i;
            hex.Append(i.ToString(lowercase ? "x2" : "X2", System.Globalization.CultureInfo.InvariantCulture));
        }

        var utf8 = Encoding.UTF8.GetBytes(hex.ToString());
        var destination = new byte[256];

        // Act
        var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.Done);
        consumed.ShouldBe(512);
        written.ShouldBe(256);
        destination.ShouldBe(values);
    }

    [Theory]
    [InlineData("01-02-FD-FE-FF")]
    [InlineData("00 01 02FD FE FF")]
    [InlineData("000102FDFEFF  ")]
    [InlineData("  000102FDFEFF")]
    [InlineData("\u200B 000102FDFEFF")]
    [InlineData("0\u0308")]
    [InlineData("0x")]
    [InlineData("x0")]
    public void FromHexString_InvalidInput_ReturnsInvalidData(string invalidInput)
    {
        // Arrange
        var utf8 = Encoding.UTF8.GetBytes(invalidInput);
        var buffer = new byte[invalidInput.Length / 2];

        // Act
        var status = Convert.FromHexString(utf8, buffer, out _, out _);

        // Assert
        status.ShouldBe(OperationStatus.InvalidData);
    }

    [Fact]
    public void FromHexString_ZeroLength_ReturnsDone()
    {
        // Act
        var status = Convert.FromHexString(ReadOnlySpan<byte>.Empty, Span<byte>.Empty, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.Done);
        consumed.ShouldBe(0);
        written.ShouldBe(0);
    }

    [Fact]
    public void FromHexString_TooShortDestination_FillsItAndReturnsDestinationTooSmall()
    {
        // Arrange
        const int destinationSize = 10;
        var destination = new byte[destinationSize];
        var hex = Utf8Hex(RandomBytes((destinationSize * 2) + 1));

        // Act
        var status = Convert.FromHexString(hex, destination, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.DestinationTooSmall);
        consumed.ShouldBe(destinationSize * 2);
        written.ShouldBe(destinationSize);
    }

    [Fact]
    public void FromHexString_TooLongDestination_ReturnsDone()
    {
        // Arrange
        var hex = Utf8Hex([255, 255, 255]);
        var buffer = new byte[100];

        // Act
        var status = Convert.FromHexString(hex, buffer, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.Done);
        consumed.ShouldBe(hex.Length);
        written.ShouldBe(hex.Length / 2);
    }

    [Fact]
    public void FromHexString_ExactDestination_ReturnsDone()
    {
        // Arrange
        var hex = "ffffff"u8.ToArray();
        var buffer = new byte[3];

        // Act
        var status = Convert.FromHexString(hex, buffer, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.Done);
        consumed.ShouldBe(hex.Length);
        written.ShouldBe(hex.Length / 2);
    }

    [Fact]
    public void FromHexString_ExactDestinationTrailingCharacter_ReturnsNeedMoreData()
    {
        // Arrange
        var hex = "fffff"u8.ToArray();
        var buffer = new byte[2];

        // Act
        var status = Convert.FromHexString(hex, buffer, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.NeedMoreData);
        consumed.ShouldBe(hex.Length - 1);
        written.ShouldBe(hex.Length / 2);
    }

    [Fact]
    public void FromHexString_OddOrSingleDigit_ReturnsNeedMoreData()
    {
        // Arrange
        const int destinationSize = 10;
        var destination = new byte[destinationSize];
        var hex = Utf8Hex(RandomBytes(destinationSize));

        // Act
        var single = Convert.FromHexString(hex.AsSpan(0, 1), destination, out var singleConsumed, out var singleWritten);
        var oneOff = Convert.FromHexString(hex.AsSpan(0, hex.Length - 1), destination, out var oneOffConsumed, out var oneOffWritten);
        var twoOff = Convert.FromHexString(hex.AsSpan(0, hex.Length - 2), destination, out var twoOffConsumed, out var twoOffWritten);

        // Assert
        single.ShouldBe(OperationStatus.NeedMoreData);
        singleConsumed.ShouldBe(0);
        singleWritten.ShouldBe(0);
        oneOff.ShouldBe(OperationStatus.NeedMoreData);
        oneOffConsumed.ShouldBe(hex.Length - 2);
        oneOffWritten.ShouldBe((hex.Length - 2) / 2);
        twoOff.ShouldBe(OperationStatus.Done);
        twoOffConsumed.ShouldBe(hex.Length - 2);
        twoOffWritten.ShouldBe((hex.Length - 2) / 2);
    }
}
