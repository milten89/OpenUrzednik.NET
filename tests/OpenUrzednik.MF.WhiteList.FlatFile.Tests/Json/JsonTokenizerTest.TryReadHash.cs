using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonTokenizerTest
{
    // 64 bytes 0x00, 0x11, ..., 0x3F written as 128 digits in mixed case.
    private static readonly string HashDigits = string.Concat(Enumerable.Range(0, 64).Select(i => i % 2 == 0 ? i.ToString("x2", System.Globalization.CultureInfo.InvariantCulture) : i.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void TryReadHash_FirstValueOfAnArray_DecodesItAndMovesPastIt()
    {
        // Arrange
        var (tokenizer, data, position) = InArray("[ \"" + HashDigits + "\"]");
        var hash = new byte[WhiteListFlatFileHash.Size];

        // Act
        var read = tokenizer.TryReadHash(data, ref position, hash);

        // Assert
        read.ShouldBeTrue();
        hash.ShouldBe(Enumerable.Range(0, 64).Select(i => (byte)i).ToArray());
        position.ShouldBe(data.Length - 1);
        tokenizer.Read(data, ref position, final: true).ShouldBe(JsonRead.Token);
        tokenizer.TokenType.ShouldBe(System.Text.Json.JsonTokenType.EndArray);
    }

    [Fact]
    public void TryReadHash_ValueAfterACommaAndWhitespace_ConsumesThemAndDecodesIt()
    {
        // Arrange
        var (tokenizer, data, position) = InArray("[\"" + HashDigits + "\"\r\n\t, \"" + HashDigits + "\"]");
        var hash = new byte[WhiteListFlatFileHash.Size];
        tokenizer.TryReadHash(data, ref position, hash).ShouldBeTrue();

        // Act
        var read = tokenizer.TryReadHash(data, ref position, hash);

        // Assert
        read.ShouldBeTrue();
        position.ShouldBe(data.Length - 1);
    }

    [Fact]
    public void TryReadHash_ArrayEnd_ReturnsFalseAndLeavesItToRead()
    {
        // Arrange
        var (tokenizer, data, position) = InArray("[\"" + HashDigits + "\" ]");
        var hash = new byte[WhiteListFlatFileHash.Size];
        tokenizer.TryReadHash(data, ref position, hash).ShouldBeTrue();
        var after = position;

        // Act
        var read = tokenizer.TryReadHash(data, ref position, hash);

        // Assert
        read.ShouldBeFalse();
        position.ShouldBe(after);
        tokenizer.Read(data, ref position, final: true).ShouldBe(JsonRead.Token);
        tokenizer.TokenType.ShouldBe(System.Text.Json.JsonTokenType.EndArray);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(127)]
    [InlineData(128)]
    public void TryReadHash_DataEndsInsideTheValueAfterAComma_ConsumesTheCommaAndReadWaits(int digits)
    {
        // Arrange: the pass ends inside the second value, or just before its closing quote.
        var (tokenizer, data, position) = InArray("[\"" + HashDigits + "\" , \"" + new string(HashDigits.ToCharArray(0, digits)));
        var hash = new byte[WhiteListFlatFileHash.Size];
        tokenizer.TryReadHash(data, ref position, hash).ShouldBeTrue();
        var comma = position + 2;

        // Act
        var read = tokenizer.TryReadHash(data, ref position, hash);

        // Assert
        read.ShouldBeFalse();
        position.ShouldBe(comma);
        tokenizer.Read(data, ref position, final: false).ShouldBe(JsonRead.None);
        position.ShouldBe(comma + 1);
    }

    [Theory]
    [InlineData("\"", 127, "\"")]
    [InlineData("\"", 129, "\"")]
    [InlineData("\"g", 127, "\"")]
    [InlineData("\"", 127, "g\"")]
    [InlineData("\"", 127, "\"\"")]
    [InlineData("\"\\u0030", 122, "\"")]
    [InlineData("0", 128, "\"")]
    [InlineData("\"", 128, "x")]
    [InlineData("1", 0, "")]
    [InlineData("[]", 0, "")]
    public void TryReadHash_OtherValue_ReturnsFalseAndLeavesItToRead(string before, int digits, string after)
    {
        // Arrange
        var (tokenizer, data, position) = InArray("[" + before + new string('a', digits) + after + ", 1]");
        var hash = new byte[WhiteListFlatFileHash.Size];

        // Act
        var read = tokenizer.TryReadHash(data, ref position, hash);

        // Assert
        read.ShouldBeFalse();
        position.ShouldBe(1);
    }

    // A tokenizer that has read the array's start, at its first value.
    private static (JsonTokenizer Tokenizer, byte[] Data, int Position) InArray(string json)
    {
        var tokenizer = new JsonTokenizer();
        var data = Utf8(json);
        var position = 0;
        tokenizer.Read(data, ref position, final: false).ShouldBe(JsonRead.Token);
        tokenizer.TokenType.ShouldBe(System.Text.Json.JsonTokenType.StartArray);
        return (tokenizer, data, position);
    }
}
