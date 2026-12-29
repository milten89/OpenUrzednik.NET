using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;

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

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task Open_InvalidHeader_ReturnsHeaderInvalidNamingTheHeader(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the magic's last byte.
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        BlockDays.Overwrite(path, 7, [0x0B]);

        // Act
        var result = FileDayLookup.Open(readMethod, path, ArchiveFixtures.Day);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
        error.Field.ShouldBe("magic");
        error.Message.ShouldContain("header");
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task Open_FileOfAnotherLength_ReturnsCountMismatchNamingTheLengths(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(path, bytes.AsSpan(0, bytes.Length - 1).ToArray(), TestContext.Current.CancellationToken);

        // Act
        var result = FileDayLookup.Open(readMethod, path, ArchiveFixtures.Day);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileCountMismatchError>();
        (error.ExpectedLength, error.ActualLength).ShouldBe((bytes.LongLength, bytes.LongLength - 1));
        error.Message.ShouldContain("length");
    }

    [Theory]
    [InlineData(WhiteListFlatFileReadMethod.MemoryMapped)]
    [InlineData(WhiteListFlatFileReadMethod.RandomAccess)]
    public async Task Open_InvalidMask_ReturnsHeaderInvalidNamingTheMasks(WhiteListFlatFileReadMethod readMethod)
    {
        // Arrange: the last character of the first mask, with the block table and the header's checksum written anew.
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        BlockDays.Overwrite(path, BlockDays.Layout(path).MasksOffset + 25, [(byte)'Z']);
        BlockDays.RewriteChecksums(path);

        // Act
        var result = FileDayLookup.Open(readMethod, path, ArchiveFixtures.Day);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
        error.Field.ShouldBe("masks");
        error.Message.ShouldContain("mask");
    }
}
