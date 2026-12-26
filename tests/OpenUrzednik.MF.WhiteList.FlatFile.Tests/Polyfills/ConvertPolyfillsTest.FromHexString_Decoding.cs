// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// No dotnet/runtime tests: these tests are ours (#482). The polyfill's table loop isn't .NET's code: every digit and every position
// goes through a decoder of the test's own, and net10.0 runs the same tests on the BCL's decoder, which proves that decoder agrees
// with .NET's.
using System.Buffers;

using FsCheck;
using FsCheck.Fluent;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Polyfills;

// Convert.FromHexString(ReadOnlySpan<byte>, Span<byte>, out int, out int) on the byte values, the positions and the lengths the flat
// file uses (a hash's 128 digits into 64 bytes), against ReferenceDecode. net472 runs the polyfill, net10.0 the BCL.
public partial class ConvertPolyfillsTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 300;
    private const ulong FixedSeed = 482;

    // A hash's 128 digits and 64 bytes: the sizes of JsonDayDecoder's and Sha512Sum's calls.
    private const int HashDigits = 128;
    private const int HashBytes = 64;

    private const byte Sentinel = 0xAA;

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void FromHexString_Decoding_EveryByteValueInAHash_DecodesItInAnyCase(bool highUpper, bool lowUpper)
    {
        // Arrange: the 256 byte values at each of a hash's 64 positions (the value rotated by the position).
        var expected = new byte[HashBytes];
        var destination = new byte[HashBytes];
        for (var rotation = 0; rotation < 256; rotation++)
        {
            for (var i = 0; i < HashBytes; i++)
                expected[i] = (byte)(i + rotation);

            var utf8 = Utf8Digits(expected, highUpper, lowUpper);

            // Act
            var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

            // Assert
            status.ShouldBe(OperationStatus.Done);
            consumed.ShouldBe(HashDigits);
            written.ShouldBe(HashBytes);
            destination.ShouldBe(expected);
        }
    }

    [Fact]
    public void FromHexString_Decoding_EveryByteValueAsADigit_DecodesTheHexDigitsAndRejectsTheRest()
    {
        // Arrange: each of the 256 byte values as the high and as the low digit of the first and the last pair of a hash, next to digits
        // of every kind, so a wrong entry of the lookup shows in both halves.
        var destination = new byte[HashBytes];
        foreach (var partner in new[] { (byte)'0', (byte)'9', (byte)'A', (byte)'F', (byte)'a', (byte)'f' })
        {
            for (var value = 0; value < 256; value++)
            {
                foreach (var position in new[] { 0, 1, HashDigits - 2, HashDigits - 1 })
                {
                    var utf8 = Enumerable.Repeat(partner, HashDigits).ToArray();
                    utf8[position] = (byte)value;
                    var expected = ReferenceDecode(utf8, destination.Length);
                    destination.AsSpan().Fill(Sentinel);

                    // Act
                    var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

                    // Assert
                    status.ShouldBe(expected.Status);
                    consumed.ShouldBe(expected.Consumed);
                    written.ShouldBe(expected.Written);
                    destination.AsSpan(0, written).ToArray().ShouldBe(expected.Bytes);
                    (status == OperationStatus.Done).ShouldBe(DigitValue((byte)value) >= 0);
                }
            }
        }
    }

    [Fact]
    public void FromHexString_Decoding_AnInvalidByteAtEveryPositionOfAHash_ReturnsInvalidDataWithTheValidPrefix()
    {
        // Arrange: every byte that isn't a hex digit at each of the 128 positions of a hash, in a text of mixed case.
        var bytes = new byte[HashBytes];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 37) + 11);

        var valid = Utf8Digits(bytes, true, false);
        var destination = new byte[HashBytes];
        for (var position = 0; position < HashDigits; position++)
        {
            for (var value = 0; value < 256; value++)
            {
                if (DigitValue((byte)value) >= 0)
                    continue;

                var utf8 = (byte[])valid.Clone();
                utf8[position] = (byte)value;
                destination.AsSpan().Fill(Sentinel);

                // Act
                var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

                // Assert: .NET reports the digits before the failing pair, and one more when its second digit is the bad one.
                status.ShouldBe(OperationStatus.InvalidData);
                consumed.ShouldBe(position);
                written.ShouldBe(position / 2);
                destination.AsSpan(0, written).ToArray().ShouldBe(bytes.AsSpan(0, written).ToArray());
            }
        }
    }

    [Fact]
    public void FromHexString_Decoding_BothDigitsOfAPairInvalid_ReturnsInvalidDataBeforeTheFirst()
    {
        // Arrange
        var utf8 = "0123xy89"u8.ToArray();
        var destination = new byte[4];

        // Act
        var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

        // Assert
        status.ShouldBe(OperationStatus.InvalidData);
        consumed.ShouldBe(5);
        written.ShouldBe(2);
        destination.AsSpan(0, 2).ToArray().ShouldBe(new byte[] { 0x01, 0x23 });
    }

    [Fact]
    public void FromHexString_Decoding_EveryLengthAndDestinationSize_ReportsAsTheReferenceDoes()
    {
        // Arrange: the lengths up to a little past a hash's, odd ones included, into every destination from empty to past the decoded size.
        var bytes = new byte[80];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 29) + 7);

        var digits = Utf8Digits(bytes, false, true);
        var destination = new byte[80];
        for (var length = 0; length <= HashDigits + 5; length++)
        {
            var utf8 = digits.AsSpan(0, length).ToArray();
            for (var size = 0; size <= (length / 2) + 2; size++)
            {
                var expected = ReferenceDecode(utf8, size);
                destination.AsSpan().Fill(Sentinel);

                // Act
                var status = Convert.FromHexString(utf8, destination.AsSpan(0, size), out var consumed, out var written);

                // Assert
                status.ShouldBe(expected.Status);
                consumed.ShouldBe(expected.Consumed);
                written.ShouldBe(expected.Written);
                destination.AsSpan(0, written).ToArray().ShouldBe(expected.Bytes);
            }
        }
    }

    [Theory]
    [InlineData(HashDigits - 1, OperationStatus.NeedMoreData, HashDigits - 2, HashBytes - 1)]
    [InlineData(HashDigits + 1, OperationStatus.NeedMoreData, HashDigits, HashBytes)]
    [InlineData(HashDigits, OperationStatus.Done, HashDigits, HashBytes)]
    public void FromHexString_Decoding_AHashWithADigitMoreOrLess_ReportsTheLengthAndWritesTheCompletePairs(int length, OperationStatus expectedStatus, int expectedConsumed, int expectedWritten)
    {
        // Arrange
        var utf8 = Enumerable.Repeat((byte)'e', length).ToArray();
        var destination = new byte[HashBytes];

        // Act
        var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

        // Assert
        status.ShouldBe(expectedStatus);
        consumed.ShouldBe(expectedConsumed);
        written.ShouldBe(expectedWritten);
        destination.AsSpan(0, written).ToArray().ShouldBe(Enumerable.Repeat((byte)0xEE, written).ToArray());
    }

    [Fact]
    public void FromHexString_Decoding_RandomTextsAndDestinations_AgreeWithTheReference()
    {
        // Arrange: bytes as digits in any case, one position replaced by any byte in two cases of three, a digit or two cut off the end,
        // into a destination of any size around the decoded one.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Bytes, byte[] Choices, byte Cut, byte Size)>();
        var property = Prop.ForAll(inputs, input =>
        {
            var utf8 = Utf8Digits(input.Bytes, true, true);
            for (var i = 0; i < utf8.Length && input.Choices.Length > 0; i++)
            {
                if ((input.Choices[i % input.Choices.Length] & 1) != 0)
                    utf8[i] |= 0x20;
            }

            if (input.Choices.Length > 2 && utf8.Length > 0 && input.Choices[0] % 3 != 0)
                utf8[input.Choices[1] % utf8.Length] = input.Choices[2];

            utf8 = utf8.AsSpan(0, utf8.Length - Math.Min(input.Cut % 3, utf8.Length)).ToArray();
            var size = input.Size % (input.Bytes.Length + 4);
            var expected = ReferenceDecode(utf8, size);
            var destination = new byte[size];

            var status = Convert.FromHexString(utf8, destination, out var consumed, out var written);

            status.ShouldBe(expected.Status);
            consumed.ShouldBe(expected.Consumed);
            written.ShouldBe(expected.Written);
            destination.AsSpan(0, written).ToArray().ShouldBe(expected.Bytes);
        });

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }

    // The digits of bytes as UTF-8: each byte's high digit in upper or lower case, and its low digit in either.
    private static byte[] Utf8Digits(ReadOnlySpan<byte> bytes, bool highUpper, bool lowUpper)
    {
        const string upper = "0123456789ABCDEF";
        const string lower = "0123456789abcdef";
        var highs = highUpper ? upper : lower;
        var lows = lowUpper ? upper : lower;
        var utf8 = new byte[bytes.Length * 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            utf8[2 * i] = (byte)highs[bytes[i] >> 4];
            utf8[(2 * i) + 1] = (byte)lows[bytes[i] & 0xF];
        }

        return utf8;
    }

    // What .NET's Convert.FromHexString(ReadOnlySpan<byte>, Span<byte>, out int, out int) documents, written pair by pair with no table.
    private static (OperationStatus Status, int Consumed, int Written, byte[] Bytes) ReferenceDecode(byte[] utf8, int destinationSize)
    {
        var pairs = utf8.Length / 2;
        var odd = utf8.Length % 2 == 1;
        if (pairs == 0)
            return (odd ? OperationStatus.NeedMoreData : OperationStatus.Done, 0, 0, []);

        OperationStatus status;
        var usable = utf8.Length;
        if (destinationSize < pairs)
        {
            usable = destinationSize * 2;
            pairs = destinationSize;
            status = OperationStatus.DestinationTooSmall;
        }
        else if (odd)
        {
            usable--;
            status = OperationStatus.NeedMoreData;
        }
        else
        {
            status = OperationStatus.Done;
        }

        var decoded = new byte[pairs];
        for (var pair = 0; pair < pairs; pair++)
        {
            var high = DigitValue(utf8[2 * pair]);
            var low = DigitValue(utf8[(2 * pair) + 1]);
            if (high < 0 || low < 0)
            {
                // The digits before the failing pair, and the first of it when only its second digit is bad.
                var consumed = (2 * pair) + (low < 0 ? 1 : 0);
                return (OperationStatus.InvalidData, consumed, consumed / 2, decoded.AsSpan(0, consumed / 2).ToArray());
            }

            decoded[pair] = (byte)((high << 4) | low);
        }

        return (status, usable, pairs, decoded);
    }

    private static int DigitValue(byte digit) => digit switch
    {
        >= (byte)'0' and <= (byte)'9' => digit - '0',
        >= (byte)'a' and <= (byte)'f' => digit - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => digit - 'A' + 10,
        _ => -1,
    };
}
