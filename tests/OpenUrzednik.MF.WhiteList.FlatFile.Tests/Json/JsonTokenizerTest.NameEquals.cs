using System.Text.Json;

using OpenUrzednik.MF.WhiteList.FlatFile.Json;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Json;

public sealed partial class JsonTokenizerTest
{
    [Theory]
    [InlineData("naglowek", true)]
    [InlineData("nag\\u006cowek", true)]
    [InlineData("nag\\u006Cowek", true)]
    [InlineData("\\u006Eaglowek", true)]
    [InlineData("naglowe\\u006B", true)]
    [InlineData("\\u006E\\u0061\\u0067\\u006C\\u006F\\u0077\\u0065\\u006b", true)]
    [InlineData("nag\\u106Cowek", false)]
    [InlineData("nag\\u016Cowek", false)]
    [InlineData("nag\\u00ECowek", false)]
    [InlineData("nag\\u006Dowek", false)]
    [InlineData("nag\\u0000owek", false)]
    [InlineData("nag\\/owek", false)]
    [InlineData("naglowe\\n", false)]
    [InlineData("naglowek\\n", false)]
    [InlineData("naglowek\\u0041", false)]
    [InlineData("nag\\u006c", false)]
    [InlineData("naglowe", false)]
    [InlineData("naglowekk", false)]
    [InlineData("Naglowek", false)]
    [InlineData("", false)]
    [InlineData("\\uD800", false)]
    [InlineData("\\uD800abcdefgh", false)]
    [InlineData("naglow\\uD83D\\uDE00", false)]
    [InlineData("nagłowek", false)]
    public void NameEquals_Name_MatchesValueTextEquals(string name, bool expected)
    {
        // Arrange
        var data = Utf8("{\"" + name + "\":1}");
        var tokenizer = new JsonTokenizer();
        var position = 0;
        tokenizer.Read(data, ref position, final: true).ShouldBe(JsonRead.Token);
        tokenizer.Read(data, ref position, final: true).ShouldBe(JsonRead.Token);

        // Act
        var equal = tokenizer.NameEquals(data, "naglowek"u8);

        // Assert
        equal.ShouldBe(expected);
        equal.ShouldBe(ValueTextEquals(data, "naglowek"u8));
    }

    // Utf8JsonReader's answer for the name of {"name":1}; false where it throws (JsonTokenizer.NameEquals's remarks).
    private static bool ValueTextEquals(byte[] data, ReadOnlySpan<byte> expected)
    {
        var reader = new Utf8JsonReader(data);
        reader.Read();
        reader.Read();
        try
        {
            return reader.ValueTextEquals(expected);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
