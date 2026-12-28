using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed class FileDayLookupTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped, typeof(MappedDayLookup))]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess, typeof(RandomAccessDayLookup))]
    public async Task Open_ReadMethod_OpensTheDayWithIt(WhiteListFlatFileReadMethod readMethod, Type expected)
    {
        // Arrange
        var (path, active, _) = await StoreDays.MinistryCopyAsync(_directory);

        // Act
        var result = FileDayLookup.Open(readMethod, path, ArchiveFixtures.Day);

        // Assert
        using var lookup = result.Value;
        lookup.ShouldBeOfType(expected);
        lookup.Find([active[0]]).Value.ShouldBe(WhiteListFlatFileMatch.Active(0));
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task Open_OtherDay_ReturnsTheLookupsError(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);

        // Act
        var result = FileDayLookup.Open(readMethod, path, ArchiveFixtures.Day.AddDays(1));

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        MappedFiles.ShouldBeReleased(path);
    }
}
