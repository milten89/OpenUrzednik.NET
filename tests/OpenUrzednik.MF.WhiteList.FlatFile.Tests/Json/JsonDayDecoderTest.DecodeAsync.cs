using System.Text;
using System.Text.Json;

using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonDayDecoderTest
{
    [Fact]
    public async Task DecodeAsync_MinistryLayout_WritesAFileTheValidatorAccepts()
    {
        // Arrange: more active hashes than one write holds (1,024), read in small pieces.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2_500);
        var exempt = SortedHashes(faker, 40);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(active, exempt, masks: Masks(Mask, "XX10202525YYYYYYYYYYYYYYYY")), directory, chunk: 97);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.Date.ShouldBe(SampleDay);
        result.Value.TransformationCount.ShouldBe(5000);
        result.Value.ActiveCount.ShouldBe(2_500);
        result.Value.ExemptCount.ShouldBe(40);
        result.Value.Masks.ShouldBe([Mask, "XX10202525YYYYYYYYYYYYYYYY"]);
        directory.Files().Length.ShouldBe(1);
        var (info, readActive, readExempt) = await ReadBackAsync(directory);
        info.Masks.ShouldBe(result.Value.Masks);
        readActive.ShouldBe(active);
        readExempt.ShouldBe(exempt);
    }

    [Fact]
    public async Task DecodeAsync_DefaultLimits_DecodesTheDay()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        using var directory = new TempDirectory();
        using var stream = Stream(MinistryJson(active, []));

        // Act
        var result = await JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        (await ReadBackAsync(directory)).Active.ShouldBe(active);
    }

    [Fact]
    public async Task DecodeAsync_BothListsInOnePass_WritesEachHashToItsList()
    {
        // Arrange: a buffer that holds the whole document, so one pass stages the active hashes and the exempt ones after them, and
        // the exempt list starts in the middle of the stage (the small buffer of the other tests holds one hash a pass).
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);
        var exempt = SortedHashes(faker, 3);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(active, exempt), directory, bufferLength: 4096);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        var (_, readActive, readExempt) = await ReadBackAsync(directory);
        readActive.ShouldBe(active);
        readExempt.ShouldBe(exempt);
    }

    [Fact]
    public async Task DecodeAsync_ExemptBeforeActiveAndHeaderLast_PutsTheListsInFileOrder()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 1_100);
        var exempt = SortedHashes(faker, 1_030);
        var json = Document(("maski", Masks(Mask)), (ExemptName, List(exempt)), (ActiveName, List(active)), ("naglowek", Header()));
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        directory.Files().Length.ShouldBe(1);
        var (_, readActive, readExempt) = await ReadBackAsync(directory);
        readActive.ShouldBe(active);
        readExempt.ShouldBe(exempt);
    }

    [Fact]
    public async Task DecodeAsync_UnknownProperties_SkipsThem()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);
        var exempt = SortedHashes(faker, 2);
        var header = "{\"schemat\":{\"a\":[1,{\"b\":[]}],\"c\":{}},\"dataGenerowaniaDanych\":\"20261212\",\"x\":[[\"y\"]],\"liczbaTransformacji\":\"5000\",\"z\":null}";
        var json = Document(("wersja", "{\"a\":{\"b\":[1,2,{\"c\":\"d\"}]},\"e\":[]}"), ("naglowek", header), ("pusta", "[[],[[]]]"),
            (ActiveName, List(active)), ("liczba", "12.5"), (ExemptName, List(exempt)), ("tekst", "\"t\""), ("maski", Masks(Mask)), ("koniec", "{}"));
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        var (_, readActive, readExempt) = await ReadBackAsync(directory);
        readActive.ShouldBe(active);
        readExempt.ShouldBe(exempt);
    }

    [Fact]
    public async Task DecodeAsync_PrettyPrintedWithEmptyLists_DecodesTheDay()
    {
        // Arrange
        var json = "{\n  \"naglowek\": {\n    \"dataGenerowaniaDanych\": \"20261212\",\n    \"liczbaTransformacji\": 5000\n  },\n"
            + "  \"skrotyPodatnikowCzynnych\": [ ],\n  \"skrotyPodatnikowZwolnionych\": [\n  ],\n  \"maski\": []\n}\n";
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory, chunk: 1);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.ActiveCount.ShouldBe(0);
        result.Value.ExemptCount.ShouldBe(0);
        result.Value.Masks.ShouldBeEmpty();
        result.Value.TransformationCount.ShouldBe(5000);
    }

    [Fact]
    public async Task DecodeAsync_UppercaseHex_DecodesTheSameBytes()
    {
        // Arrange
        var hash = HashOf((0, 0xAB), (63, 0xCD));
        var json = MinistryJson([], []).Replace("\"skrotyPodatnikowCzynnych\":[]", "\"skrotyPodatnikowCzynnych\":[\"" + Hex(hash).ToUpperInvariant() + "\"]", StringComparison.Ordinal);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        (await ReadBackAsync(directory)).Active.Single().ShouldBe(hash);
    }

    [Theory]
    [InlineData("\"1\"", 1)]
    [InlineData("\"100000\"", 100_000)]
    [InlineData("1", 1)]
    [InlineData("100000", 100_000)]
    public async Task DecodeAsync_RoundsAtTheLimits_AreAccepted(string rounds, int expected)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], header: Header(rounds: rounds)), directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.TransformationCount.ShouldBe(expected);
    }

    [Theory]
    [InlineData("\"0\"")]
    [InlineData("\"100001\"")]
    [InlineData("0")]
    [InlineData("100001")]
    [InlineData("5000.5")]
    [InlineData("12345678901")]
    [InlineData("\"50a0\"")]
    [InlineData("\"\\u0035000\"")]
    [InlineData("true")]
    [InlineData("null")]
    public async Task DecodeAsync_InvalidRounds_IsSerializationError(string rounds)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], header: Header(rounds: rounds)), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("20261212")]
    [InlineData("\"2026121\"")]
    [InlineData("\"1011231\"")]
    [InlineData("\"000101231\"")]
    [InlineData("\"202612121\"")]
    [InlineData("\"2026-12-1\"")]
    [InlineData("\"20261332\"")]
    [InlineData("\"\\u00320261212\"")]
    [InlineData("null")]
    public async Task DecodeAsync_InvalidDate_IsSerializationError(string date)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], header: Header(date: date)), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_OtherDay_IsDateMismatchError()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], header: Header(date: "\"20261211\"")), directory);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        error.ExpectedDate.ShouldBe(new DateTime(2026, 12, 12));
        error.ActualDate.ShouldBe(new DateTime(2026, 12, 11));
        directory.Files().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{\"liczbaTransformacji\":\"5000\"}")]
    [InlineData("{\"dataGenerowaniaDanych\":\"20261212\"}")]
    [InlineData("{\"dataGenerowaniaDanych\":\"20261212\",\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"}")]
    [InlineData("{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\",\"liczbaTransformacji\":\"5000\"}")]
    [InlineData("[]")]
    [InlineData("\"20261212\"")]
    public async Task DecodeAsync_InvalidHeader_IsSerializationError(string header)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], header: header), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("naglowek")]
    [InlineData(ActiveName)]
    [InlineData(ExemptName)]
    [InlineData("maski")]
    public async Task DecodeAsync_MissingProperty_IsSerializationError(string missing)
    {
        // Arrange
        (string Name, string Value)[] properties = [("naglowek", Header()), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]")];
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(properties.Where(property => property.Name != missing).ToArray()), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("naglowek")]
    [InlineData(ActiveName)]
    [InlineData(ExemptName)]
    [InlineData("maski")]
    public async Task DecodeAsync_DuplicateProperty_IsSerializationError(string duplicate)
    {
        // Arrange
        (string Name, string Value)[] properties = [("naglowek", Header()), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]")];
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document([.. properties, properties.Single(property => property.Name == duplicate)]), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData(ActiveName, "{}")]
    [InlineData(ExemptName, "\"x\"")]
    [InlineData("maski", "{}")]
    public async Task DecodeAsync_PropertyOfWrongKind_IsSerializationError(string name, string value)
    {
        // Arrange
        (string Name, string Value)[] properties = [("naglowek", Header()), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]")];
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(properties.Select(property => property.Name == name ? (name, value) : property).ToArray()), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("naglowek", "[]", "The flat file's JSON has no single header object.")]
    [InlineData("naglowek", null, "The flat file's JSON has no single header object.")]
    [InlineData(ActiveName, "{}", "The flat file's JSON has no single array of active taxpayers.")]
    [InlineData(ActiveName, null, "The flat file's JSON has no single array of active taxpayers.")]
    [InlineData(ExemptName, "\"x\"", "The flat file's JSON has no single array of exempt taxpayers.")]
    [InlineData(ExemptName, null, "The flat file's JSON has no single array of exempt taxpayers.")]
    [InlineData("maski", "{}", "The flat file's JSON has no single array of masks.")]
    [InlineData("maski", null, "The flat file's JSON has no single array of masks.")]
    public async Task DecodeAsync_SectionOfAnotherKindOrTwice_SaysWhich(string name, string? value, string message)
    {
        // Arrange: a value of another kind in the section's place, or (null) the section a second time after the others.
        (string Name, string Value)[] properties = [("naglowek", Header()), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]")];
        (string Name, string Value)[] document = value is null
            ? [.. properties, properties.Single(property => property.Name == name)]
            : properties.Select(property => property.Name == name ? (name, value) : property).ToArray();
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(document), directory);

        // Assert
        ShouldFailToParse(result, directory);
        result.Errors[0].Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("[null]")]
    [InlineData("[[]]")]
    [InlineData("[\"ab\"]")]
    public async Task DecodeAsync_ListValueNotAHash_IsSerializationError(string list)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(("naglowek", Header()), (ActiveName, "[]"), (ExemptName, list), ("maski", "[]")), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData(127)]
    [InlineData(129)]
    public async Task DecodeAsync_HashOfOtherLength_IsSerializationError(int length)
    {
        // Arrange
        using var directory = new TempDirectory();
        var list = "[\"" + new string('a', length) + "\"]";

        // Act
        var result = await DecodeAsync(Document(("naglowek", Header()), (ActiveName, list), (ExemptName, "[]"), ("maski", "[]")), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(127)]
    public async Task DecodeAsync_HashWithNonHexDigit_IsSerializationError(int position)
    {
        // Arrange
        var hex = new char[128];
        hex.AsSpan().Fill('0');
        hex[position] = 'g';
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(("naglowek", Header()), (ActiveName, "[\"" + new string(hex) + "\"]"), (ExemptName, "[]"), ("maski", "[]")), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_EscapedHash_IsSerializationError()
    {
        // Arrange: \u0030 is "0", so the text decodes to 128 hex digits, but the file never escapes them.
        using var directory = new TempDirectory();
        var list = "[\"\\u0030" + new string('0', 122) + "\"]";

        // Act
        var result = await DecodeAsync(Document(("naglowek", Header()), (ActiveName, list), (ExemptName, "[]"), ("maski", "[]")), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData(WhiteListFlatFileList.Active, 1_500)]
    [InlineData(WhiteListFlatFileList.Exempt, 3)]
    public async Task DecodeAsync_UnsortedList_IsNotSortedErrorWithThePosition(WhiteListFlatFileList list, int index)
    {
        // Arrange: the hash at index repeats the one before it, many reads into the active list.
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2_000);
        hashes[index] = hashes[index - 1];
        var active = list == WhiteListFlatFileList.Active ? hashes : [];
        var exempt = list == WhiteListFlatFileList.Exempt ? hashes : [];
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(active, exempt), directory);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileNotSortedError>();
        error.List.ShouldBe(list);
        error.Index.ShouldBe(index);
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_ListAtTheLimit_IsAccepted()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(SortedHashes(faker, 3), SortedHashes(faker, 3)), directory, maxListCount: 3);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
    }

    [Fact]
    public async Task DecodeAsync_ListOverTheLimit_IsSerializationError()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(SortedHashes(faker, 3), SortedHashes(faker, 4)), directory, maxListCount: 3);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_MasksAtTheLimit_AreAccepted()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], masks: Masks(Enumerable.Repeat(Mask, 10_000).ToArray())), directory, bufferLength: 64 * 1024);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.Masks.Count.ShouldBe(10_000);
    }

    [Fact]
    public async Task DecodeAsync_MasksOverTheLimit_IsSerializationError()
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], masks: Masks(Enumerable.Repeat(Mask, 10_001).ToArray())), directory, bufferLength: 64 * 1024);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("[\"XX10101423YYYYYYYYYYYYYYY\"]")]
    [InlineData("[\"XX10101423YYYYYYYYYYYYYYYZ\"]")]
    [InlineData("[\"\\u0058X10101423YYYYYYYYYYYYYYYY\"]")]
    [InlineData("[26]")]
    public async Task DecodeAsync_InvalidMask_IsSerializationError(string masks)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson([], [], masks: masks), directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"naglowek\"")]
    [InlineData("")]
    [InlineData("{\"naglowek\":")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"maski\":[] ,}")]
    public async Task DecodeAsync_NotTheMinistryObject_IsSerializationError(string json)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_TruncatedJson_IsSerializationErrorWithTheJsonException()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var json = MinistryJson(SortedHashes(faker, 5), []);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json.Substring(0, json.Length - 30), directory);

        // Assert
        ShouldFailToParse(result, directory);
        ((SerializationError)result.Errors[0]).Exception.ShouldBeAssignableTo<System.Text.Json.JsonException>();
    }

    [Fact]
    public async Task DecodeAsync_TokenLongerThanTheBuffer_IsSerializationError()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(SortedHashes(faker, 1), []), directory, bufferLength: 129);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_TokenFillingTheBuffer_IsDecoded()
    {
        // Arrange: a hash token with its quotes is 130 bytes, and the comma before it is read with it.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 4);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(active, []), directory, bufferLength: 131);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        (await ReadBackAsync(directory)).Active.ShouldBe(active);
    }

    [Fact]
    public async Task DecodeAsync_JsonAtTheLengthLimit_IsDecoded()
    {
        // Arrange
        var json = MinistryJson([], []);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory, maxLength: json.Length);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
    }

    [Fact]
    public async Task DecodeAsync_JsonOverTheLengthLimit_IsSerializationError()
    {
        // Arrange
        var json = MinistryJson([], []);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory, maxLength: json.Length - 1);

        // Assert
        ShouldFailToParse(result, directory);
    }

    [Fact]
    public async Task DecodeAsync_CancelledToken_ThrowsAndDeletesTheFile()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var stream = Stream(MinistryJson([], []));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, cancellation.Token));
        directory.Files().ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_ExistingOutputFile_ThrowsIOException()
    {
        // Arrange
        using var directory = new TempDirectory();
        await File.WriteAllTextAsync(directory.File("day.bin"), "kept", TestContext.Current.CancellationToken);
        using var stream = Stream(MinistryJson([], []));

        // Act & Assert
        await Should.ThrowAsync<IOException>(() => JsonDayDecoder.DecodeAsync(stream, directory.File("day.bin"), SampleDay, TestContext.Current.CancellationToken));
        (await File.ReadAllTextAsync(directory.File("day.bin"), TestContext.Current.CancellationToken)).ShouldBe("kept");
    }

    [Fact]
    public async Task DecodeAsync_EveryTruncation_MatchesTheReference()
    {
        // Arrange: a decode per input and pass size; Stryker.NET would rerun them all for each mutant of the JSON and binary shards, so they
        // stay out of the mutation shards (ADR-0028's time budget), as the other comparisons with the reference below do.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = SmallMinistryJson();
        using var directory = new TempDirectory();

        // Act
        var differences = await CompareAllWithReferenceAsync(Enumerable.Range(0, json.Length + 1).Select(length => json.AsSpan(0, length).ToArray()), directory, int.MaxValue, 97);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_EverySingleByteChange_MatchesTheReference()
    {
        // Arrange: each byte in turn replaced by structural characters, a space and a control character, but for the inner digits of the
        // hashes (JsonTokenizerTest changes every byte of a smaller sample in more ways); out of the mutation shard as
        // DecodeAsync_EveryTruncation_MatchesTheReference.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = SmallMinistryJson();
        var replacements = "{}[]\",: "u8.ToArray().Append((byte)0x01).ToArray();
        var inputs = Enumerable.Range(0, json.Length)
            .Where(position => !IsInnerHashDigit(json, position))
            .SelectMany(position => replacements.Where(replacement => json[position] != replacement).Select(replacement =>
            {
                var changed = (byte[])json.Clone();
                changed[position] = replacement;
                return changed;
            }));
        using var directory = new TempDirectory();

        // Act
        var differences = await CompareAllWithReferenceAsync(inputs, directory, int.MaxValue);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_MinistryTestDay_MatchesTheReferenceInPassesOfEverySize()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = ArchiveFixtures.Bytes("20191121.json");
        using var directory = new TempDirectory();
        var differences = new List<string>();

        // Act
        foreach (var chunk in new[] { 1, 2, 3, 7, 64, 129, 130, 131, 1000, int.MaxValue })
        {
            var difference = await CompareWithReferenceAsync(json, directory, chunk, day: ArchiveFixtures.Day);
            if (difference is not null)
                differences.Add(difference);
        }

        // Assert
        differences.ShouldBeEmpty();
        (await DecodeAsync(Encoding.UTF8.GetString(json), directory)).Errors.Single().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
    }

    [Theory]
    [InlineData(140)]
    [InlineData(200)]
    [InlineData(1000)]
    public async Task DecodeAsync_SmallBuffers_MatchTheReference(int bufferLength)
    {
        // Arrange: from 133 bytes up, the reference's buffer holds a hash with the comma and the whitespace before it (it reads them as
        // one token), so both decode the day.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = SmallMinistryJson();
        using var directory = new TempDirectory();

        // Act
        var difference = await CompareWithReferenceAsync(json, directory, 50, bufferLength);

        // Assert
        difference.ShouldBeNull();
    }

    [Theory]
    // Whitespace of every kind everywhere, and none.
    [InlineData(" { \"naglowek\" : { \"dataGenerowaniaDanych\" : \"20261212\" , \"liczbaTransformacji\" : \"5000\" } , \"skrotyPodatnikowCzynnych\" : [ \"%A\" , \"%B\" ] , \"skrotyPodatnikowZwolnionych\" : [ ] , \"maski\" : [ \"%M\" ] } ")]
    [InlineData("\t{\r\n\"naglowek\"\t:\r{\n\"dataGenerowaniaDanych\"\n:\t\"20261212\"\r,\n\"liczbaTransformacji\":\t5000\r}\n,\"skrotyPodatnikowCzynnych\":[\r\n\t\"%A\"\r\n\t,\r\n\t\"%B\"\r\n],\"skrotyPodatnikowZwolnionych\":[\n],\"maski\":[\t\"%M\"\t]\r\n}\r\n")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%A\",\"%B\"],\"skrotyPodatnikowZwolnionych\":[\"%A\"],\"maski\":[]}")]
    // Other orders of the sections and of the header's properties, skipped properties of every kind, duplicate skipped properties.
    [InlineData("{\"maski\":[\"%M\"],\"x\":1,\"skrotyPodatnikowZwolnionych\":[\"%B\"],\"x\":[],\"naglowek\":{\"liczbaTransformacji\":1,\"y\":{\"z\":[{}]},\"dataGenerowaniaDanych\":\"20261212\",\"y\":null},\"skrotyPodatnikowCzynnych\":[\"%A\"],\"x\":{\"a\":[[],{\"b\":\"\\\"\"}]}}")]
    // Escaped property names: the sections, the header's properties, and duplicates spelled differently.
    [InlineData("{\"nag\\u006cowek\":{\"\\u0064ataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacj\\u0069\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionyc\\u0068\":[],\"\\u006Daski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[],\"mask\\u0069\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\",\"liczba\\u0054ransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"\\uD800abcdefgh\":1,\"nag\\u106Cowek\":2,\"maski\\n\":3,\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    // Escapes in skipped strings and in values the decoder checks.
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\",\"s\":\"\\\"\\\\\\/\\b\\f\\n\\r\\t\\u0041\\uD83D\\uDE00\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"2026121\\u0032\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[\"XX10101423YYYYYYYYYYYYYYY\\u0059\"]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"\\u0030%A\"],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    // The rounds as numbers out of the range or of another form.
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":2147483648},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":-5000},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":-0},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":5e3},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":5000.0},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":999999999},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":1000000000},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"0005000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":0/},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":truex},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    // A byte order mark, content after the root, nesting at and over the limit, values of the wrong kind in the lists.
    [InlineData("\uFEFF{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]} {}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[],\"x\":%63}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[],\"x\":%64}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%A\",[]],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%A\",1],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%A\" \"%B\"],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%A\",],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%B\",\"%A\",x],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%B\",\"%A\",\"ab\"],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    [InlineData("{\"naglowek\":{\"dataGenerowaniaDanych\":\"20261211\",\"liczbaTransformacji\":\"5000\"},\"skrotyPodatnikowCzynnych\":[\"%B\",\"%A\",x],\"skrotyPodatnikowZwolnionych\":[],\"maski\":[]}")]
    public async Task DecodeAsync_Variant_MatchesTheReference(string template)
    {
        // Arrange: %A < %B are hashes, %M a mask, %N N nested arrays.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2);
        var json = template.Replace("%A", Hex(hashes[0]), StringComparison.Ordinal).Replace("%B", Hex(hashes[1]), StringComparison.Ordinal)
            .Replace("%M", Mask, StringComparison.Ordinal)
            .Replace("%63", new string('[', 63) + new string(']', 63), StringComparison.Ordinal)
            .Replace("%64", new string('[', 64) + new string(']', 64), StringComparison.Ordinal);
        using var directory = new TempDirectory();
        var bytes = Encoding.UTF8.GetBytes(json);

        // Act
        var differences = await CompareAllWithReferenceAsync([bytes], directory, int.MaxValue, 1, 64, 131);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_LongStringInASkippedProperty_MatchesTheReference()
    {
        // Arrange: a string of 200,000 bytes fits the default buffer; with a 64 KiB one it doesn't.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = Encoding.UTF8.GetBytes(Document(("naglowek", Header()), ("x", "\"" + new string('x', 200_000) + "\""), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]")));
        using var directory = new TempDirectory();

        // Act
        var whole = await CompareWithReferenceAsync(json, directory, 4096);
        var small = await CompareWithReferenceAsync(json, directory, 4096, 64 * 1024);

        // Assert
        whole.ShouldBeNull();
        small.ShouldBeNull();
    }

    [Fact]
    public async Task DecodeAsync_RandomDocuments_MatchTheReference()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        using var directory = new TempDirectory();
        var documents = ArbMap.Default.ArbFor<(byte[] Active, byte[] Exempt, byte[] Layout, byte[] Change, PositiveInt Chunk)>();
        var property = Prop.ForAll(documents, async document =>
        {
            var json = RandomDocument(document.Active, document.Exempt, document.Layout, document.Change);
            var difference = await CompareWithReferenceAsync(json, directory, document.Chunk.Get);
            difference.ShouldBeNull();
        });

        // Act & Assert: FsCheck blocks on each case's task, so it runs off the test's synchronization context; the first failing case
        // throws, shrunk, with its seed.
        await Task.Run(() => property.Check(config), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DecodeAsync_InvalidJsonInALaterPass_ExceptionNamesTheProblemAndItsByte()
    {
        // Arrange: the unexpected 'x' after the active list's second hash, read in passes of 100 bytes.
        var faker = new Faker().WithConstantSeed();
        var json = MinistryJson(SortedHashes(faker, 2), []).Replace("\"]", "\"x]", StringComparison.Ordinal);
        var at = json.IndexOf('x', StringComparison.Ordinal);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory, chunk: 100);

        // Assert
        ShouldFailToParse(result, directory);
        var error = (SerializationError)result.Errors[0];
        error.Message.ShouldBe("The flat file's JSON can't be read.");
        error.Exception.ShouldBeOfType<JsonException>().Message.ShouldBe(FormattableString.Invariant($"The flat file's JSON has an unexpected character at byte {at}."));
    }

    [Fact]
    public async Task DecodeAsync_TokenCutShortAfterSeveralPasses_ExceptionNamesWhereItStarts()
    {
        // Arrange: the JSON ends inside the mask, which starts after the lists.
        var json = MinistryJson([], []);
        var at = json.IndexOf(Mask, StringComparison.Ordinal) - 1;
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json.Substring(0, at + 5), directory, chunk: 30);

        // Assert
        ShouldFailToParse(result, directory);
        ((SerializationError)result.Errors[0]).Exception!.Message.ShouldBe(FormattableString.Invariant($"The flat file's JSON is cut short at byte {at}."));
    }

    [Fact]
    public async Task DecodeAsync_HashFillingTheWholeBuffer_IsDecoded()
    {
        // Arrange: the comma before a hash isn't part of it, so a buffer of one hash with its quotes is enough.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 4);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(MinistryJson(active, []), directory, bufferLength: 130);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        (await ReadBackAsync(directory)).Active.ShouldBe(active);
    }

    [Fact]
    public async Task DecodeAsync_WhitespaceLongerThanTheBuffer_IsDecoded()
    {
        // Arrange: runs of whitespace longer than the buffer between hashes, before a cut-short token and at the end: whitespace is no token.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        var spaces = new string(' ', 450);
        var json = MinistryJson(active, []).Replace("\",\"", "\"," + spaces + "\"", StringComparison.Ordinal).Replace("\"maski\"", spaces + "\"maski\"", StringComparison.Ordinal) + spaces;
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory, bufferLength: 200, chunk: 170);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        (await ReadBackAsync(directory)).Active.ShouldBe(active);
    }

    [Fact]
    public async Task DecodeAsync_EscapedPropertyNames_AreTheProperties()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 2);
        var json = Document(("nag\\u006Cowek", "{\"\\u0064ataGenerowaniaDanych\":\"20261212\",\"liczbaTransformacj\\u0069\":7}"),
            ("skrotyPodatnikow\\u0043zynnych", List(active)), (ExemptName, "[]"), ("mask\\u0069", Masks(Mask)));
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
        result.Value.TransformationCount.ShouldBe(7);
        result.Value.Masks.ShouldBe([Mask]);
        (await ReadBackAsync(directory)).Active.ShouldBe(active);
    }

    [Fact]
    public async Task DecodeAsync_PropertyNameWithALoneSurrogate_IsSkipped()
    {
        // Arrange: Utf8JsonReader.ValueTextEquals threw InvalidOperationException on this name before #483.
        using var directory = new TempDirectory();
        var json = Document(("\\uD800abcdefgh", "1"), ("naglowek", Header()), (ActiveName, "[]"), (ExemptName, "[]"), ("maski", "[]"));

        // Act
        var result = await DecodeAsync(json, directory);

        // Assert
        result.IsSuccess.ShouldBeTrue(result.IsSuccess ? "" : result.Errors[0].Message);
    }

    [Theory]
    [InlineData("[\"ab\"]", 3, "A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.")]
    [InlineData("[%A,1]", 3, "A list of the flat file's JSON holds a value that isn't a hash of 128 hex digits.")]
    [InlineData("[%A,%B]", 1, "A list of the flat file's JSON is longer than the limit.")]
    [InlineData("[%A,1]", 1, "A list of the flat file's JSON is longer than the limit.")]
    [InlineData("[1]", 0, "A list of the flat file's JSON is longer than the limit.")]
    public async Task DecodeAsync_ListValueThatIsNoHashOrOverTheLimit_SaysWhich(string list, long maxListCount, string message)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2);
        var text = list.Replace("%A", "\"" + Hex(hashes[0]) + "\"", StringComparison.Ordinal).Replace("%B", "\"" + Hex(hashes[1]) + "\"", StringComparison.Ordinal);
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(Document(("naglowek", Header()), (ActiveName, text), (ExemptName, "[]"), ("maski", "[]")), directory, maxListCount: maxListCount);

        // Assert
        ShouldFailToParse(result, directory);
        result.Errors[0].Message.ShouldBe(message);
    }
}
