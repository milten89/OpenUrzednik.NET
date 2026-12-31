using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void HasBytes_ItsOwnBytes_IsTrue()
    {
        // Arrange: random bytes, so no field is zero and a mutated combination of the fields can't still give zero.
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(WhiteListFlatFileHash.Size);

        // Act & Assert
        WhiteListFlatFileHash.FromBytes(bytes).HasBytes(bytes).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(FieldBytes))]
    public void HasBytes_OneByteDiffers_IsFalse(int index)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(WhiteListFlatFileHash.Size);
        var hash = WhiteListFlatFileHash.FromBytes(bytes);
        bytes[index] ^= 0x10;

        // Act & Assert
        hash.HasBytes(bytes).ShouldBeFalse();
    }
}
