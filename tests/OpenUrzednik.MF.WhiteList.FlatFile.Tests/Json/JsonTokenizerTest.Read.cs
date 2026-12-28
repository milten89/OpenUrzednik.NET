using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonTokenizerTest
{
    // The property's cases and seed in CI and local runs (PropertyChecks).
    private const int FixedCases = 300;
    private const ulong FixedSeed = 483;

    [Fact]
    public void Read_SampleInPassesOfEverySize_MatchesUtf8JsonReader()
    {
        // Arrange
        var sizes = Enumerable.Range(1, 160).Append(Whole).ToArray();

        // Act
        var differences = Differences([Utf8(Sample)], sizes);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public void Read_EveryTruncationOfTheSample_MatchesUtf8JsonReader()
    {
        // Act
        var differences = Differences(Truncations(Utf8(Sample)), Whole, 3);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public void Read_EverySingleByteChangeOfTheSample_MatchesUtf8JsonReader()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);

        // Act
        var differences = Differences(SingleByteChanges(Utf8(Sample)), Whole, 2);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public void Read_MinistryTestDayAndEveryTruncation_MatchesUtf8JsonReader()
    {
        // Arrange: the ministry's test JSON, CRLF, tabs and a string with UTF-8 in its header.
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var json = ArchiveFixtures.Bytes("20191121.json");

        // Act
        var differences = Differences(Truncations(json), Whole);
        differences.AddRange(Differences([json], 1, 129, 130, 131, 4096));

        // Assert
        differences.ShouldBeEmpty();
    }

    [Theory]
    // Values at the root, empty and whitespace-only inputs, what may follow the root.
    [InlineData("")]
    [InlineData(" \t\r\n")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("0")]
    [InlineData("-")]
    [InlineData("true")]
    [InlineData("{} ")]
    [InlineData("{}x")]
    [InlineData("{}{}")]
    [InlineData("{},")]
    [InlineData("\uFEFF{}")]
    [InlineData("\f{}")]
    [InlineData("{\u000B}")]
    [InlineData("{/**/}")]
    [InlineData("// c\n{}")]
    // Containers: separators, trailing commas, ends of the wrong kind, a value where a name belongs.
    [InlineData("{\"a\":1,}")]
    [InlineData("{\"a\":1,,\"b\":2}")]
    [InlineData("[1,]")]
    [InlineData("[,1]")]
    [InlineData("[1 2]")]
    [InlineData("{\"a\" 1}")]
    [InlineData("{\"a\"::1}")]
    [InlineData("{\"a\":}")]
    [InlineData("{1:2}")]
    [InlineData("{\"a\":1 \"b\":2}")]
    [InlineData("{\"a\":[}")]
    [InlineData("{\"a\":{]}")]
    [InlineData("{\"a\":[1}]}")]
    [InlineData("[{\"a\":1]}")]
    [InlineData("{]")]
    [InlineData("[}")]
    [InlineData("}")]
    [InlineData("]")]
    [InlineData("{\"a\":{},\"b\":[1,2],\"c\":{\"d\":3}}")]
    [InlineData("[{},[],{\"a\":[]},[{}]]")]
    // Numbers.
    [InlineData("[0,-0,1,-1,10,9876543210,0.0,1.5,-0.25,1e5,1E5,1e+5,1e-5,1.5E-10,0e0,-0.0e-0]")]
    [InlineData("[01]")]
    [InlineData("[-01]")]
    [InlineData("[00]")]
    [InlineData("[1.]")]
    [InlineData("[.5]")]
    [InlineData("[1.e5]")]
    [InlineData("[1e]")]
    [InlineData("[1e+]")]
    [InlineData("[1e-]")]
    [InlineData("[1ee5]")]
    [InlineData("[1.5.5]")]
    [InlineData("[--1]")]
    [InlineData("[+1]")]
    [InlineData("[-]")]
    [InlineData("[-a]")]
    [InlineData("[1a]")]
    [InlineData("[1\"]")]
    [InlineData("[1/]")]
    [InlineData("[1}")]
    [InlineData("[0x10]")]
    [InlineData("[1e5.5]")]
    [InlineData("[Infinity]")]
    [InlineData("[NaN]")]
    [InlineData("[1 ]")]
    [InlineData("[1\t,2\r]")]
    // Literals.
    [InlineData("[true,false,null]")]
    [InlineData("[tru]")]
    [InlineData("[truex]")]
    [InlineData("[trUe]")]
    [InlineData("[fals]")]
    [InlineData("[falsy]")]
    [InlineData("[nul]")]
    [InlineData("[nulll]")]
    [InlineData("[True]")]
    [InlineData("[t]")]
    [InlineData("[n")]
    [InlineData("[true")]
    [InlineData("[truefalse]")]
    // Strings and their escapes.
    [InlineData("[\"\",\"a b\",\"\\\"\",\"\\\\\",\"\\/\",\"\\b\",\"\\f\",\"\\n\",\"\\r\",\"\\t\",\"\\u0000\",\"\\u09aF\",\"\\uFfFf\"]")]
    [InlineData("[\"\\a\"]")]
    [InlineData("[\"\\U0041\"]")]
    [InlineData("[\"\\x41\"]")]
    [InlineData("[\"\\'\"]")]
    [InlineData("[\"\\u\"]")]
    [InlineData("[\"\\u0\"]")]
    [InlineData("[\"\\u00\"]")]
    [InlineData("[\"\\u004\"]")]
    [InlineData("[\"\\u004G\"]")]
    [InlineData("[\"\\u/000\"]")]
    [InlineData("[\"\\u:000\"]")]
    [InlineData("[\"\\u@000\"]")]
    [InlineData("[\"\\ug000\"]")]
    [InlineData("[\"\\u`000\"]")]
    [InlineData("[\"\\uD800\"]")]
    [InlineData("[\"\\")]
    [InlineData("[\"\\u12")]
    [InlineData("[\"abc")]
    [InlineData("[\"a\u0001b\"]")]
    [InlineData("[\"a\u001Fb\"]")]
    [InlineData("[\"a\tb\"]")]
    [InlineData("[\"a\nb\"]")]
    [InlineData("[\"a\u007Fb\"]")]
    [InlineData("[\"ąę\"]")]
    [InlineData("[\"a\" \"b\"]")]
    [InlineData("[\"a\":1]")]
    // Property names.
    [InlineData("{\"\":1}")]
    [InlineData("{\"a\\u0062\":1,\"\\n\":2}")]
    [InlineData("{\"a\u0001\":1}")]
    [InlineData("{\"a\\q\":1}")]
    [InlineData("{\"a\"")]
    [InlineData("{\"a\" ")]
    [InlineData("{\"a\" :")]
    [InlineData("{\"a")]
    [InlineData("{'a':1}")]
    [InlineData("{a:1}")]
    public void Read_GrammarCase_MatchesUtf8JsonReader(string json)
    {
        // Act
        var differences = Differences([Utf8(json)], Whole, 1, 2, 3);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    public void Read_NestedContainers_MatchesUtf8JsonReaderAtTheDepthLimit(int depth)
    {
        // Arrange: depth containers in all, the root object included, as arrays and as objects.
        var arrays = "{\"a\":" + new string('[', depth - 1) + new string(']', depth - 1) + "}";
        var objects = string.Concat(Enumerable.Repeat("{\"a\":", depth - 1)) + "{}" + new string('}', depth - 1);

        // Act
        var differences = Differences([Utf8(arrays), Utf8(objects)], Whole, 5);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Fact]
    public void Read_LongStringsAndNumbers_MatchesUtf8JsonReader()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.ExhaustiveSkippedUnderStryker);
        var text = new string('x', 100_000);
        var json = "{\"" + text + "\":\"" + text + "\\n" + text + "\",\"n\":" + new string('7', 50_000) + ".5e" + new string('1', 1000) + "}";

        // Act
        var differences = Differences([Utf8(json)], Whole, 4096);

        // Assert
        differences.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":[1,2", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":\"b", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":\"b\\", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":\"b\\u00", "The flat file's JSON is cut short")]
    [InlineData("{\"a\"", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":tr", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":1.", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":-", "The flat file's JSON is cut short")]
    [InlineData("{\"a\":1e", "The flat file's JSON is cut short")]
    [InlineData("{} x", "The flat file's JSON has an unexpected character")]
    [InlineData("{\"a\":1 2}", "The flat file's JSON has an unexpected character")]
    [InlineData("{1}", "The flat file's JSON has an unexpected character")]
    [InlineData("{\"a\" 1}", "The flat file's JSON has an unexpected character")]
    [InlineData("{\"a\":1]", "The flat file's JSON has an unexpected character")]
    [InlineData("[1,]", "The flat file's JSON has an unexpected character")]
    [InlineData("{\"a\":x}", "The flat file's JSON has an unexpected character")]
    [InlineData("{\"a\":\"\u0001\"}", "The flat file's JSON has a control character in the string")]
    [InlineData("{\"a\":\"\\x\"}", "The flat file's JSON has an invalid escape in the string")]
    [InlineData("{\"a\":\"\\u12x4\"}", "The flat file's JSON has an invalid escape in the string")]
    [InlineData("{\"a\":nul}", "The flat file's JSON has an invalid literal")]
    [InlineData("{\"a\":01}", "The flat file's JSON has an invalid number")]
    [InlineData("{\"a\":-x}", "The flat file's JSON has an invalid number")]
    [InlineData("{\"a\":1.x}", "The flat file's JSON has an invalid number")]
    [InlineData("{\"a\":1e+}", "The flat file's JSON has an invalid number")]
    public void Read_InvalidJson_GivesTheProblem(string json, string problem)
    {
        // Arrange
        var tokenizer = new JsonTokenizer();
        var data = Utf8(json);
        var position = 0;
        var read = JsonRead.Token;

        // Act
        while (read == JsonRead.Token)
            read = ReadOn(tokenizer, data, ref position, final: true);

        // Assert
        read.ShouldBe(JsonRead.Invalid);
        tokenizer.Problem.ShouldBe(problem);
    }

    [Fact]
    public void Read_TooDeep_GivesTheProblem()
    {
        // Arrange
        var tokenizer = new JsonTokenizer();
        var data = Utf8(new string('[', JsonTokenizer.MaxDepth + 1));
        var position = 0;
        var read = JsonRead.Token;

        // Act
        while (read == JsonRead.Token)
            read = ReadOn(tokenizer, data, ref position, final: false);

        // Assert
        read.ShouldBe(JsonRead.Invalid);
        tokenizer.Problem.ShouldBe("The flat file's JSON nests more than 64 containers");
        position.ShouldBe(JsonTokenizer.MaxDepth);
    }

    [Fact]
    public void Read_WhitespaceAndCommaBeforeATokenCutShort_AreConsumed()
    {
        // Arrange: the comma and the whitespace around it belong to no token, so the next pass needn't hold them.
        var tokenizer = new JsonTokenizer();
        var data = Utf8("[1 ,  \"ab");
        var position = 0;
        tokenizer.Read(data, ref position, final: false).ShouldBe(JsonRead.Token);
        tokenizer.Read(data, ref position, final: false).ShouldBe(JsonRead.Token);

        // Act
        var read = tokenizer.Read(data, ref position, final: false);

        // Assert
        read.ShouldBe(JsonRead.None);
        position.ShouldBe(6);
    }

    [Fact]
    public void Read_RandomJsonLikeInputs_MatchesUtf8JsonReader()
    {
        // Arrange
        Assert.SkipWhen(PropertyChecks.UnderStryker, PropertyChecks.SkippedUnderStryker);
        var config = PropertyChecks.Create(FixedCases, FixedSeed);
        var inputs = ArbMap.Default.ArbFor<(byte[] Choices, PositiveInt Chunk)>();
        var property = Prop.ForAll(inputs, input =>
        {
            var json = FromAlphabet(input.Choices);
            var chunk = input.Chunk.Get;
            Trace(json, chunk).ShouldBe(ReferenceTrace(json, chunk), Show(json));
        });

        // Act & Assert: the first failing case throws, shrunk, with its seed.
        property.Check(config);
    }

    // Random bytes as JSON-like text: each byte picks a piece of JSON, so most inputs are valid or nearly so.
    private static byte[] FromAlphabet(byte[] choices)
    {
        string[] pieces =
        [
            "{", "}", "[", "]", ",", ":", " ", "\n", "\"a\"", "\"b\":", "\"", "\\", "\\u00", "\\n", "0", "1", "-", ".", "e", "+", "true", "false",
            "null", "\"" + new string('c', 128) + "\"", "x", "\u0001", "\"ż\"", "1.5", "{\"k\":", "[1,", "\"\\uD800\"",
        ];
        return Utf8(string.Concat(choices.Select(choice => pieces[choice % pieces.Length])));
    }
}
