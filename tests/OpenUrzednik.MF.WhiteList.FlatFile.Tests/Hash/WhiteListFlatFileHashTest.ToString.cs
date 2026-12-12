using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void ToString_AnyHash_NeverShowsTheBytes()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(WhiteListFlatFileHash.Size);

        // Act
        var text = WhiteListFlatFileHash.FromBytes(bytes).ToString();

        // Assert
        text.ShouldBe("WhiteListFlatFileHash (64 bytes, value hidden)");
        text.ShouldNotContain(Hex(bytes).Substring(0, 8), Case.Insensitive);
        $"{WhiteListFlatFileHash.FromBytes(bytes)}".ShouldBe(text);
    }
}
