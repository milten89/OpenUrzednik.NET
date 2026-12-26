using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class DayDirectoryTest
{
    [Fact]
    public void DefaultDirectory_Always_IsTheHotFolderUnderTheGivenOne()
    {
        // Act
        var directory = DayDirectory.DefaultDirectory("root");

        // Assert
        var separator = Path.DirectorySeparatorChar;
        directory.ShouldBe($"root{separator}OpenUrzednik{separator}MF.WhiteList.FlatFile{separator}hot");
    }

    [Fact]
    public void DefaultDirectory_EmptyBase_ThrowsInvalidOperation()
    {
        // Act & Assert
        Should.Throw<InvalidOperationException>(() => DayDirectory.DefaultDirectory(string.Empty))
            .Message.ShouldContain("WhiteListFlatFileDiskStoreOptions.Directory");
    }
}
