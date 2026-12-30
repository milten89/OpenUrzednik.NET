using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task OpenDamagedBinaryAsync_DamagedListBlock_ReturnsTheDayWithTheBlock()
    {
        // Arrange: the fixtures' 15 active and 2 exempt hashes all lie in block 0, so it's both lists' only run.
        var sut = CreateSut();
        var bytes = await BinaryFileAsync();
        bytes[BinaryDayFormat.ActiveListOffset + 100] ^= 0x01;
        using var file = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenDamagedBinaryAsync(Day.AddHours(7), file, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        using var day = result.Value;
        day.DamagedBlocks.ShouldBe([0L]);
        day.ActiveDamage.ShouldHaveSingleItem().Count.ShouldBe(ArchiveFixtures.ActiveCount);
        day.ExemptDamage.ShouldHaveSingleItem().Count.ShouldBe(ArchiveFixtures.ExemptCount);
        file.CanRead.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenDamagedBinaryAsync_ValidFile_ReturnsTheDayWithNoDamage()
    {
        // Arrange
        var sut = CreateSut();
        using var file = new MemoryStream(await BinaryFileAsync());

        // Act
        var result = await sut.OpenDamagedBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldBeTheTestDay(result);
        result.Value.DamagedBlocks.ShouldBeEmpty();
        result.Value.Dispose();
    }

    [Fact]
    public async Task OpenDamagedBinaryAsync_DamagedTable_ReturnsChecksumMismatchAndDeletesTheCopy()
    {
        // Arrange
        var sut = CreateSut();
        var bytes = await BinaryFileAsync();
        bytes[bytes.Length - 1] ^= 0x01;
        using var file = new MemoryStream(bytes);

        // Act
        var result = await sut.OpenDamagedBinaryAsync(Day, file, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMismatchError>(result);
    }
}
