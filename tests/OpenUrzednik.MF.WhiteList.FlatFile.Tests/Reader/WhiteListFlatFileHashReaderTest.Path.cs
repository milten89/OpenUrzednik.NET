using Bogus;

using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Reader;

public sealed partial class WhiteListFlatFileHashReaderTest
{
    [Fact]
    public async Task ReadAsync_FileOfAPath_IsSharedWithOtherReadersAndDeletes()
    {
        // Arrange: the day's file stays open while the store's other readers read it and its retiring day deletes it
        var faker = new Faker().WithConstantSeed();
        var (hashes, file) = List(faker, 4);
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        await File.WriteAllBytesAsync(path, file, TestContext.Current.CancellationToken);
        using var reader = new WhiteListFlatFileHashReader(path, Offset, 4, 0);
        var first = new WhiteListFlatFileHash[1];
        await reader.ReadAsync(first, TestContext.Current.CancellationToken);

        // Act
        using var other = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        File.Delete(path);
        var rest = new WhiteListFlatFileHash[3];
        var read = await reader.ReadAsync(rest, TestContext.Current.CancellationToken);

        // Assert
        first[0].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[0]));
        read.ShouldBe(3);
        rest[2].ShouldBe(WhiteListFlatFileHash.FromBytes(hashes[3]));
    }
}
