namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class RandomAccessDayLookupTest
{
    [Fact]
    public async Task Dispose_OpenDay_ClosesTheFile()
    {
        // Arrange
        var (lookup, path, _, _) = await OpenMinistryAsync();

        // Act
        lookup.Dispose();

        // Assert
        MappedFiles.ShouldBeReleased(path);
    }
}
