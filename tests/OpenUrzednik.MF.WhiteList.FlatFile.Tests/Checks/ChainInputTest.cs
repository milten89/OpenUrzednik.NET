using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public class ChainInputTest
{
    [Theory]
    [InlineData(2019, 11, 21, "201911219810000054")]
    [InlineData(1, 1, 1, "000101011234563218")]
    [InlineData(9999, 12, 31, "999912311234563218")]
    public void WriteNip_AnyDay_WritesTheDateAsYyyyMMddAndTheNip(int year, int month, int day, string expected)
    {
        // Arrange
        var message = new byte[ChainInput.NipMessageLength];
        var nip = expected.Substring(8);

        // Act
        ChainInput.WriteNip(message, new DateOnly(year, month, day), nip);

        // Assert
        Encoding.ASCII.GetString(message).ShouldBe(expected);
    }

    [Fact]
    public void WriteAccount_AfterTheNip_WritesTheAccountsDigits()
    {
        // Arrange
        var message = new byte[ChainInput.PairMessageLength];
        ChainInput.WriteNip(message, new DateOnly(2019, 11, 21), "9810000054");

        // Act
        ChainInput.WriteAccount(message, "70102035709724546729803218".AsSpan());

        // Assert
        Encoding.ASCII.GetString(message).ShouldBe("20191121" + "9810000054" + "70102035709724546729803218");
    }

    [Fact]
    public void Lengths_Always_AreDateNipAndAccount()
    {
        // Act & Assert
        (ChainInput.NipMessageLength, ChainInput.PairMessageLength).ShouldBe((18, 44));
    }
}
