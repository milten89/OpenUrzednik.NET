using Bogus;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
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
}
