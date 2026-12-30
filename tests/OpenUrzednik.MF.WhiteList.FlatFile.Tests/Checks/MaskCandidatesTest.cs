using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Checks;

public class MaskCandidatesTest
{
    private const string Prefix = "20191121" + "1810004094";

    [Fact]
    public void Messages_MaskOfTheBank_CopiesTheYDigitsAndKeepsX()
    {
        // Act
        var messages = MaskCandidates.Messages(["XX10205561YYYYXXXXXXXXXXXX"], "17102055612150976534289857", Ascii(Prefix), out var count);

        // Assert
        count.ShouldBe(1);
        Encoding.ASCII.GetString(messages).ShouldBe(Prefix + "XX102055612150XXXXXXXXXXXX");
    }

    [Fact]
    public void Messages_SeveralMasks_KeepsTheMasksOfTheBankInTheDaysOrder()
    {
        // Arrange
        string[] masks = ["XX10205561YYYYYYYYXXXXXXXX", "XX10101423YYYYYYYYYYYYYYYY", "XX10205561XXXXXXXXXXYYYYYY", "1210205561YYYYYYYYYYYYYYYY"];

        // Act
        var messages = MaskCandidates.Messages(masks, "17102055612150976534289857", Ascii(Prefix), out var count);

        // Assert
        count.ShouldBe(3);
        Encoding.ASCII.GetString(messages).ShouldBe(
            Prefix + "XX1020556121509765XXXXXXXX"
            + Prefix + "XX10205561XXXXXXXXXX289857"
            + Prefix + "1210205561215097653428985" + "7");
    }

    [Theory]
    [InlineData("XX10205562YYYYXXXXXXXXXXXX")]
    [InlineData("XX00205561YYYYXXXXXXXXXXXX")]
    public void Messages_MaskOfAnotherBank_IsNoCandidate(string mask)
    {
        // Act
        var messages = MaskCandidates.Messages([mask], "17102055612150976534289857", Ascii(Prefix), out var count);

        // Assert
        count.ShouldBe(0);
        messages.ShouldBeEmpty();
    }

    [Fact]
    public void Messages_NoMasks_IsNoCandidate()
    {
        // Act
        var messages = MaskCandidates.Messages([], "17102055612150976534289857", Ascii(Prefix), out var count);

        // Assert
        count.ShouldBe(0);
        messages.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(MinistryTestPairs.Virtual), MemberType = typeof(MinistryTestPairs))]
    public async Task Messages_MinistryVirtualAccountPair_GivesAnActiveHashOfTheMinistryDay(string nip, string account)
    {
        // Arrange
        using var directory = new TempDirectory();
        using var day = await StoreDays.MinistryAsync(directory);
        using var active = day.OpenActive();
        var hashes = (await FlatFileSamples.ReadAllAsync(active, 32)).Select(FlatFileSamples.Hex).ToList();

        // Act
        var messages = MaskCandidates.Messages(day.Masks, account, Ascii("20191121" + nip), out var count);
        var candidates = new WhiteListFlatFileHash[count];
        HashChain.ComputeAll(messages, ChainInput.PairMessageLength, day.TransformationCount, candidates);

        // Assert
        var bytes = new byte[WhiteListFlatFileHash.Size];
        candidates.ShouldHaveSingleItem().CopyTo(bytes);
        hashes.ShouldContain(FlatFileSamples.Hex(bytes));
    }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
}
