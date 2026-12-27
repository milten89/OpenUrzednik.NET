using System.Globalization;

using FsCheck;
using FsCheck.Fluent;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Common;

// The hex decoder of the flat file's hashes (#482): the decoders' tests share these checks, each over every byte value, every position
// and the lengths of the flat file (128 digits into 64 bytes). TryDecode runs the BCL's decoder on net10.0 and the table decoder on
// net472; TryDecodeTable runs on both, so the net10.0 tests (and the mutation shard) reach it. Every check compares with ReferenceDecode,
// a decoder of the test's own with no table, and collects what it finds wrong instead of asserting in each of its many cases.
public sealed partial class HexDigitsTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 300;
    private const ulong FixedSeed = 482;

    // A hash: 128 digits, 64 bytes.
    private const int HashDigits = 128;
    private const int HashBytes = 64;

    private delegate bool HexDecoder(ReadOnlySpan<byte> utf8, Span<byte> destination);

    // Each byte value at each of a hash's 64 positions (the value rotated by the position), the digits in the casing.
    private static void CheckEveryByteValueInAHash(HexDecoder decode, bool highUpper, bool lowUpper)
    {
        var problems = new List<string>();
        var expected = new byte[HashBytes];
        var destination = new byte[HashBytes];
        for (var rotation = 0; rotation < 256; rotation++)
        {
            for (var i = 0; i < HashBytes; i++)
                expected[i] = (byte)(i + rotation);

            if (!decode(Utf8Digits(expected, highUpper, lowUpper), destination) || !destination.AsSpan().SequenceEqual(expected))
                problems.Add("rotation " + rotation.ToString(CultureInfo.InvariantCulture));
        }

        problems.ShouldBeEmpty();
    }

    // Each of the 256 byte values as the high and as the low digit of the first and the last pair of a hash, next to digits of every kind.
    private static void CheckEveryByteValueAsADigit(HexDecoder decode)
    {
        var problems = new List<string>();
        var destination = new byte[HashBytes];
        foreach (var partner in new[] { (byte)'0', (byte)'9', (byte)'A', (byte)'F', (byte)'a', (byte)'f' })
        {
            for (var value = 0; value < 256; value++)
            {
                foreach (var position in new[] { 0, 1, HashDigits - 2, HashDigits - 1 })
                    CheckOneDigit(decode, partner, (byte)value, position, destination, problems);
            }
        }

        problems.ShouldBeEmpty();
    }

    private static void CheckOneDigit(HexDecoder decode, byte partner, byte value, int position, byte[] destination, List<string> problems)
    {
        var utf8 = new byte[HashDigits];
        utf8.AsSpan().Fill(partner);
        utf8[position] = value;
        var expected = ReferenceDecode(utf8, HashBytes);

        var ok = decode(utf8, destination);
        if (ok != expected.Ok || (ok && !destination.AsSpan().SequenceEqual(expected.Bytes)))
            problems.Add("byte " + value.ToString(CultureInfo.InvariantCulture) + " at " + position.ToString(CultureInfo.InvariantCulture));
    }

    // Every byte that isn't a hex digit at each of the 128 positions of a hash of mixed case.
    private static void CheckAnInvalidByteAtEveryPosition(HexDecoder decode)
    {
        var problems = new List<string>();
        var bytes = new byte[HashBytes];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 37) + 11);

        var valid = Utf8Digits(bytes, true, false);
        var destination = new byte[HashBytes];
        var utf8 = new byte[HashDigits];
        for (var position = 0; position < HashDigits; position++)
        {
            for (var value = 0; value < 256; value++)
            {
                if (DigitValue((byte)value) >= 0)
                    continue;

                valid.CopyTo(utf8, 0);
                utf8[position] = (byte)value;
                if (decode(utf8, destination))
                    problems.Add("byte " + value.ToString(CultureInfo.InvariantCulture) + " at " + position.ToString(CultureInfo.InvariantCulture));
            }
        }

        problems.ShouldBeEmpty();
    }

    // Two invalid bytes at every pair of positions of a hash, and four in two pairs: the markers of several invalid digits must not cancel
    // (0xFF ^ 0xFF is 0), however they sit: in two pairs, or both digits of one pair.
    private static void CheckSeveralInvalidBytes(HexDecoder decode)
    {
        var problems = new List<string>();
        var bytes = new byte[HashBytes];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)((i * 53) + 5);

        var valid = Utf8Digits(bytes, false, false);
        var destination = new byte[HashBytes];
        var utf8 = new byte[HashDigits];
        for (var first = 0; first < HashDigits; first++)
        {
            for (var second = first + 1; second < HashDigits; second++)
            {
                valid.CopyTo(utf8, 0);
                utf8[first] = (byte)'g';
                utf8[second] = (byte)'-';
                if (decode(utf8, destination))
                    problems.Add(first.ToString(CultureInfo.InvariantCulture) + " and " + second.ToString(CultureInfo.InvariantCulture));
            }
        }

        valid.CopyTo(utf8, 0);
        foreach (var position in new[] { 0, 1, 40, 41, HashDigits - 2, HashDigits - 1 })
            utf8[position] = (byte)' ';

        if (decode(utf8, destination))
            problems.Add("six");

        problems.ShouldBeEmpty();
    }

    // Every size from none to past a hash's, valid and with an invalid digit first, last or in the middle.
    private static void CheckEverySize(HexDecoder decode)
    {
        var problems = new List<string>();
        for (var size = 0; size <= HashBytes + 6; size++)
        {
            var bytes = new byte[size];
            for (var i = 0; i < size; i++)
                bytes[i] = (byte)((i * 29) + 7);

            var utf8 = Utf8Digits(bytes, false, true);
            var destination = new byte[size];
            if (!decode(utf8, destination) || !destination.AsSpan().SequenceEqual(bytes))
                problems.Add("size " + size.ToString(CultureInfo.InvariantCulture));

            if (size == 0)
                continue;

            foreach (var position in new[] { 0, size, (2 * size) - 1 })
            {
                var digit = utf8[position];
                utf8[position] = (byte)'g';
                if (decode(utf8, destination))
                    problems.Add("size " + size.ToString(CultureInfo.InvariantCulture) + ", invalid at " + position.ToString(CultureInfo.InvariantCulture));

                utf8[position] = digit;
            }
        }

        problems.ShouldBeEmpty();
    }

    // Texts of random bytes in any case with one byte replaced by any other in two cases of three, into a destination of the decoded size.
    private static void CheckRandomTexts(HexDecoder decode)
    {
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Bytes, byte[] Choices)>();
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

            var expected = ReferenceDecode(utf8, input.Bytes.Length);
            var destination = new byte[input.Bytes.Length];

            var ok = decode(utf8, destination);

            ok.ShouldBe(expected.Ok);
            if (ok)
                destination.ShouldBe(expected.Bytes);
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

    // Decodes pair by pair with no table: whether utf8 (twice the size) holds hex digits only, and the bytes.
    private static (bool Ok, byte[] Bytes) ReferenceDecode(byte[] utf8, int size)
    {
        var decoded = new byte[size];
        for (var i = 0; i < size; i++)
        {
            var high = DigitValue(utf8[2 * i]);
            var low = DigitValue(utf8[(2 * i) + 1]);
            if (high < 0 || low < 0)
                return (false, decoded);

            decoded[i] = (byte)((high << 4) | low);
        }

        return (true, decoded);
    }

    private static int DigitValue(byte digit) => digit switch
    {
        >= (byte)'0' and <= (byte)'9' => digit - '0',
        >= (byte)'a' and <= (byte)'f' => digit - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => digit - 'A' + 10,
        _ => -1,
    };
}
