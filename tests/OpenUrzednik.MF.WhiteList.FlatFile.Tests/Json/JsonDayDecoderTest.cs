using System.Globalization;
using System.Text;
using System.Text.Json;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonDayDecoderTest
{
    // Small enough that hashes straddle the buffer's end, large enough for one hash token (130 bytes with its quotes).
    private const int SmallBuffer = 200;

    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 100;
    private const ulong FixedSeed = 483;

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> DecodeAsync(string json, TempDirectory directory, int bufferLength = SmallBuffer,
        long maxLength = long.MaxValue, long maxListCount = FlatFileLimits.MaxListCount, int chunk = int.MaxValue)
    {
        using var stream = new TrickleStream(System.Text.Encoding.UTF8.GetBytes(json), chunk);
        var settings = new DecoderSettings { BufferLength = bufferLength, MaxLength = maxLength, MaxListCount = maxListCount };
        return await JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, settings, TestContext.Current.CancellationToken);
    }

    // The decode failed with a SerializationError and left nothing in the work directory.
    private static void ShouldFailToParse(OpenUrzednikResult<BinaryDayInfo> result, TempDirectory directory)
    {
        result.IsFailure.ShouldBeTrue();
        result.Errors.Single().ShouldBeOfType<SerializationError>();
        directory.Files().ShouldBeEmpty();
    }

    // Validates the written file and reads both lists back.
    private static async Task<(BinaryDayInfo Info, List<byte[]> Active, List<byte[]> Exempt)> ReadBackAsync(TempDirectory directory)
    {
        BinaryDayInfo info;
        using (var file = File.OpenRead(directory.File("day.bin")))
        {
            var validated = await BinaryDayValidator.ValidateAsync(file, SampleDay, false, TestContext.Current.CancellationToken);
            validated.IsSuccess.ShouldBeTrue(validated.IsSuccess ? "" : validated.Errors[0].Message);
            info = validated.Value;
        }

        using var day = new WhiteListFlatFileDay(directory.File("day.bin"), info);
        using var active = day.OpenActive();
        using var exempt = day.OpenExempt();
        return (info, await ReadAllAsync(active, 333), await ReadAllAsync(exempt, 333));
    }

    // Decodes the JSON with the decoder and with the reference (Utf8JsonReaderDayDecoder: the decoder before #483) in the same passes,
    // and describes how their results differ: null when both wrote the same day file, or both failed with the same error (type, message,
    // whether a JsonException caused it, the list and index of a NotSortedError, the dates of a DateMismatchError) and left no file.
    private static async Task<string?> CompareWithReferenceAsync(byte[] json, TempDirectory directory, int chunk = int.MaxValue,
        int bufferLength = JsonDayDecoder.DefaultBufferLength, long maxListCount = FlatFileLimits.MaxListCount, DateOnly? day = null)
    {
        var settings = new DecoderSettings { BufferLength = bufferLength, MaxListCount = maxListCount };
        var expectedDay = day ?? SampleDay;
        var cancellationToken = TestContext.Current.CancellationToken;
        var actualPath = directory.File("actual.bin");
        var referencePath = directory.File("reference.bin");
        OpenUrzednikResult<BinaryDayInfo> actual;
        OpenUrzednikResult<BinaryDayInfo> reference;
        using (var stream = new TrickleStream(json, chunk))
            actual = await JsonDayDecoder.DecodeAsync(stream, actualPath, expectedDay, settings, cancellationToken);
        using (var stream = new TrickleStream(json, chunk))
            reference = await Utf8JsonReaderDayDecoder.DecodeAsync(stream, referencePath, expectedDay, settings, cancellationToken);

        var actualText = Describe(actual, actualPath);
        var referenceText = Describe(reference, referencePath);
        File.Delete(actualPath);
        File.Delete(referencePath);
        return actualText == referenceText ? null
            : Encoding.UTF8.GetString(json) + " by " + chunk.ToString(CultureInfo.InvariantCulture) + ":\n  reference " + referenceText + "\n  decoder   " + actualText;
    }

    // A result as text: the day's fields and its file's bytes, or the error and whether a file stayed.
    private static string Describe(OpenUrzednikResult<BinaryDayInfo> result, string path)
    {
        if (result.IsSuccess)
        {
            var info = result.Value;
            return FormattableString.Invariant($"day {info.Date:yyyy-MM-dd} {info.TransformationCount} {info.ActiveCount} {info.ExemptCount} {string.Join(",", info.Masks)} ")
                + Hex(File.ReadAllBytes(path));
        }

        var error = result.Errors.Single();
        var detail = error switch
        {
            SerializationError serialization => serialization.Exception is JsonException ? "JsonException" : "-",
            WhiteListFlatFileNotSortedError notSorted => notSorted.List + " " + notSorted.Index.ToString(CultureInfo.InvariantCulture),
            WhiteListFlatFileDateMismatchError mismatch => FormattableString.Invariant($"{mismatch.ExpectedDate:yyyy-MM-dd} {mismatch.ActualDate:yyyy-MM-dd}"),
            _ => "?",
        };
        return error.GetType().Name + " " + error.Message + " " + detail + (File.Exists(path) ? " with a file" : "");
    }

    // The differences of each input with the reference, by each chunk size.
    private static async Task<List<string>> CompareAllWithReferenceAsync(IEnumerable<byte[]> inputs, TempDirectory directory, params int[] chunks)
    {
        var differences = new List<string>();
        foreach (var input in inputs)
        {
            foreach (var chunk in chunks)
            {
                var difference = await CompareWithReferenceAsync(input, directory, chunk);
                if (difference is not null)
                    differences.Add(difference);
            }
        }

        return differences;
    }

    // The ministry's layout in a few hundred bytes, pretty-printed: two hashes in each list (the first exempt one in upper case), a mask,
    // the rounds as a number, and properties the decoder skips in the root and in the header.
    private static byte[] SmallMinistryJson()
    {
        var active = new[] { HashOf((0, 0x10), (63, 0x01)), HashOf((0, 0x20), (31, 0xAB)) };
        var exempt = new[] { HashOf((0, 0x05)), HashOf((0, 0x05), (63, 0xFF)) };
        var json = "{\r\n \"naglowek\": {\"dataGenerowaniaDanych\": \"20261212\", \"liczbaTransformacji\": 5000, \"schemat\": \"P\\u0050U\"},\r\n"
            + " \"skrotyPodatnikowCzynnych\": [\n\t\"" + Hex(active[0]) + "\",\n\t\"" + Hex(active[1]) + "\"\n ],\r\n"
            + " \"inne\": [1, {\"a\": null}, -2.5e3, true],\n"
            + " \"skrotyPodatnikowZwolnionych\": [\"" + Hex(exempt[0]).ToUpperInvariant() + "\", \"" + Hex(exempt[1]) + "\"],\n"
            + " \"maski\": [\"" + Mask + "\"]\n}\n";
        return Encoding.UTF8.GetBytes(json);
    }

    // A document of the ministry's layout from random bytes: a hash for each byte of `active` and `exempt` (the byte as its first and
    // last byte), sorted and distinct unless the layout says otherwise; the sections, a skipped property and the header's properties in
    // the order the layout picks, with the whitespace it picks; and, when `change` has two bytes or more, one byte replaced or the
    // document cut at a position it picks.
    private static byte[] RandomDocument(byte[] active, byte[] exempt, byte[] layout, byte[] change)
    {
        string[] spaces = ["", " ", "\n", "\r\n\t", "  "];
        var pick = 0;
        string Space() => layout.Length == 0 ? "" : spaces[layout[pick++ % layout.Length] % spaces.Length];
        bool Flag() => layout.Length > 0 && layout[pick++ % layout.Length] % 4 != 0;

        string List(byte[] values)
        {
            var hashes = values.Select(value => HashOf((0, value), (63, value)));
            var ordered = Flag() ? hashes.GroupBy(Hex).Select(group => group.First()).OrderBy(Hex, StringComparer.Ordinal) : hashes;
            return "[" + string.Join(",", ordered.Select(hash => Space() + "\"" + (Flag() ? Hex(hash) : Hex(hash).ToUpperInvariant()) + "\"" + Space())) + "]";
        }

        var rounds = Flag() ? "\"5000\"" : "5000";
        var header = Flag()
            ? "{\"dataGenerowaniaDanych\":" + Space() + "\"20261212\"," + Space() + "\"liczbaTransformacji\":" + rounds + "}"
            : "{" + Space() + "\"liczbaTransformacji\":" + rounds + ",\"x\":[1,{}]," + Space() + "\"dataGenerowaniaDanych\":\"20261212\"" + Space() + "}";
        var sections = new List<string>
        {
            "\"naglowek\":" + Space() + header,
            "\"" + ActiveName + "\":" + List(active),
            "\"" + ExemptName + "\":" + Space() + List(exempt),
            "\"maski\":" + (Flag() ? Masks(Mask) : "[]"),
            "\"inne\":{\"a\":[true,null,-1.5e2,\"\\u0041\"]}",
        };
        var rotation = layout.Length == 0 ? 0 : layout[0] % sections.Count;
        var ordered = sections.Skip(rotation).Concat(sections.Take(rotation)).ToList();
        if (Flag())
            ordered.Reverse();

        return Change(Encoding.UTF8.GetBytes(Space() + "{" + string.Join("," + Space(), ordered) + "}" + Space()), change);
    }

    // The document with one byte replaced, or cut, at a position the change picks; unchanged for a change shorter than two bytes.
    private static byte[] Change(byte[] json, byte[] change)
    {
        if (change.Length < 2)
            return json;

        var position = ((change[0] << 8) | change[1]) % json.Length;
        if (change.Length > 2 && change[2] % 5 == 0)
            return json.AsSpan(0, position).ToArray();

        var replacements = "{}[]\",:\\ 0-tx"u8;
        json[position] = change.Length > 2 ? replacements[change[2] % replacements.Length] : (byte)' ';
        return json;
    }

    // Whether json[position] is a hex digit with at least two more on each side: inside one of the hashes, not at its ends.
    private static bool IsInnerHashDigit(byte[] json, int position)
    {
        for (var i = position - 2; i <= position + 2; i++)
        {
            if (i < 0 || i >= json.Length || !Uri.IsHexDigit((char)json[i]))
                return false;
        }

        return true;
    }
}
