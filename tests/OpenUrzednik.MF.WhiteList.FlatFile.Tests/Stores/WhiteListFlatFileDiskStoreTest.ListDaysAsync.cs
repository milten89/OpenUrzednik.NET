using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class WhiteListFlatFileDiskStoreTest
{
    [Fact]
    public async Task ListDaysAsync_OtherFiles_AreIgnoredAndKept()
    {
        // Arrange
        using var directory = new TempDirectory();
        using var store = CreateDiskStore(directory);
        string[] others = ["readme.txt", "2019112.bin", "201911211.bin", "20191321.bin", "2019112a.bin", "20191121.tmp", ".import-1.tmp", ".deleted-1.tmp"];
        foreach (var name in others.Append("20191121.bin").Append("20200229.bin"))
            await File.WriteAllBytesAsync(directory.File(name), [0], Token);

        // Act
        var result = await store.ListDaysAsync(Token);

        // Assert
        result.Value.ShouldBe([MinistryDay, new DateTime(2020, 2, 29)]);
        Names(directory).Length.ShouldBe(others.Length + 2);
    }

    [Fact]
    public async Task ListDaysAsync_NoDirectory_IsEmpty()
    {
        // Arrange
        using var parent = new TempDirectory();
        using var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = parent.File("missing") });

        // Act
        var result = await store.ListDaysAsync(Token);

        // Assert
        result.Value.ShouldBeEmpty();
        Directory.Exists(parent.File("missing")).ShouldBeFalse();
    }
}
