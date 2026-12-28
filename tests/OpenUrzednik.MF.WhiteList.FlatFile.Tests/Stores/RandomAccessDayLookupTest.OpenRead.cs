using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class RandomAccessDayLookupTest
{
    [Fact]
    public async Task OpenRead_DayFile_ReadsTheWholeFile()
    {
        // Arrange
        var (lookup, path, _, _) = await OpenMinistryAsync();
        using var owned = lookup;

        // Act
        using var stream = lookup.OpenRead();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81920, TestContext.Current.CancellationToken);

        // Assert
        copy.ToArray().ShouldBe(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }
}
