using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(200_000)]
    public async Task CopyAsync_SourceWithinTheLimit_CopiesItAll(int length)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var bytes = faker.Random.Bytes(length);
        using var source = new MemoryStream(bytes);
        using var destination = new MemoryStream();

        // Act
        var copied = await WhiteListFlatFileDownloadClient.CopyAsync(source, destination, length, TestContext.Current.CancellationToken);

        // Assert
        copied.ShouldBe(length);
        destination.ToArray().ShouldBe(bytes);
    }

    [Fact]
    public async Task CopyAsync_SourceOverTheLimit_ReturnsMinusOneWithoutWritingTheLastPart()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var source = new MemoryStream(faker.Random.Bytes(10));
        using var destination = new MemoryStream();

        // Act
        var copied = await WhiteListFlatFileDownloadClient.CopyAsync(source, destination, 9, TestContext.Current.CancellationToken);

        // Assert
        copied.ShouldBe(-1);
        destination.Length.ShouldBe(0);
    }
}
