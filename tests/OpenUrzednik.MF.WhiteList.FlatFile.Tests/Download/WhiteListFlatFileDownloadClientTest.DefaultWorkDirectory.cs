using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public void DefaultWorkDirectory_Always_IsAFixedFolderUnderTheBase()
    {
        // Arrange
        var separator = Path.DirectorySeparatorChar;

        // Act
        var directory = WhiteListFlatFileDownloadClient.DefaultWorkDirectory("base");

        // Assert
        directory.ShouldBe($"base{separator}OpenUrzednik{separator}MF.WhiteList.FlatFile{separator}work");
    }

    [Fact]
    public void DefaultWorkDirectory_EmptyBase_ThrowsInvalidOperation()
    {
        // Act & Assert
        Should.Throw<InvalidOperationException>(() => WhiteListFlatFileDownloadClient.DefaultWorkDirectory(string.Empty))
            .Message.ShouldContain("WhiteListFlatFileOptions.WorkDirectory");
    }
}
