using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Hash;

public sealed partial class WhiteListFlatFileHashTest
{
    [Fact]
    public void FromBytes_SixtyFourBytes_KeepsEveryByteInOrder()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(WhiteListFlatFileHash.Size);
        var copy = new byte[WhiteListFlatFileHash.Size];

        // Act
        WhiteListFlatFileHash.FromBytes(bytes).CopyTo(copy);

        // Assert
        copy.ShouldBe(bytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(63)]
    [InlineData(65)]
    public void FromBytes_OtherLength_ThrowsArgumentException(int length)
    {
        // Act & Assert
        Should.Throw<ArgumentException>(() => WhiteListFlatFileHash.FromBytes(new byte[length])).ParamName.ShouldBe("bytes");
    }

    [Fact]
    public void FromBytes_Default_IsTheHashOfZeroBytes()
    {
        // Act
        var zero = WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size]);

        // Assert
        zero.ShouldBe(default(WhiteListFlatFileHash));
    }
}
