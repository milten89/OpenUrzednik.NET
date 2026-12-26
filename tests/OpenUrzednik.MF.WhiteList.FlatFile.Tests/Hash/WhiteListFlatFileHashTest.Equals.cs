using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void Equals_SameBytes_IsTrue()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(WhiteListFlatFileHash.Size);

        // Act & Assert
        WhiteListFlatFileHash.FromBytes(bytes).Equals(WhiteListFlatFileHash.FromBytes(bytes.ToArray())).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(FieldBytes))]
    public void Equals_OneByteDiffers_IsFalse(int index)
    {
        // Arrange
        var hash = Create((index, 1));

        // Act & Assert
        hash.Equals(default).ShouldBeFalse();
        default(WhiteListFlatFileHash).Equals(hash).ShouldBeFalse();
    }

    [Fact]
    public void Equals_BoxedEqualHash_IsTrue()
    {
        // Arrange
        var hash = Create((3, 7));

        // Act & Assert
        hash.Equals((object)Create((3, 7))).ShouldBeTrue();
    }

    [Fact]
    public void Equals_OtherObject_IsFalse()
    {
        // Arrange
        var hash = Create((3, 7));

        // Act & Assert
        hash.Equals((object)Create((3, 8))).ShouldBeFalse();
        hash.Equals("hash").ShouldBeFalse();
        // codeql[cs/null-argument-to-equals] The test checks that Equals(object) returns false for null, as its contract requires; the hash is a struct, so the call can't throw.
        hash.Equals(null).ShouldBeFalse();
    }
}
