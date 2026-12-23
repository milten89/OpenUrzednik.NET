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
}
