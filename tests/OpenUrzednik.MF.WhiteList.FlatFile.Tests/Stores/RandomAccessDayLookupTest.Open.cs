using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class RandomAccessDayLookupTest
{
    [Fact]
    public async Task Open_DayItsFileHolds_ReadsItsInfoAndKeepsTheFile()
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        using var file = PositionedFile.Open(path, 1)!;

        // Act
        var result = RandomAccessDayLookup.Open(file, ArchiveFixtures.Day);

        // Assert
        using var lookup = result.Value;
        lookup.FileLength.ShouldBe(file.Length);
        lookup.LastWriteTimeUtc.ShouldBe(file.LastWriteTimeUtc);
        lookup.Info.Date.ShouldBe(ArchiveFixtures.Day.ToPublicDate());
        lookup.Info.ActiveCount.ShouldBeGreaterThan(0);
        lookup.Info.Masks.ShouldNotBeEmpty();
        MappedFiles.ShouldBeHeld(path);
    }

    [Fact]
    public async Task Open_DayItsFileHolds_ReadsTheSameInfoAsTheMappedDay()
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        using var mapped = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        using var lookup = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Assert
        lookup.Info.ShouldBe(mapped.Info);
        lookup.FileLength.ShouldBe(mapped.FileLength);
    }

    [Fact]
    public async Task Open_OtherDay_ReturnsDateMismatchAndClosesTheFile()
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);

        // Act
        var result = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day.AddDays(1));

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        (error.ExpectedDate, error.ActualDate).ShouldBe((ArchiveFixtures.Day.AddDays(1).ToPublicDate(), ArchiveFixtures.Day.ToPublicDate()));
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public void Open_NoFile_ReturnsHeaderInvalid()
    {
        // Act
        var result = RandomAccessDayLookup.Open((PositionedFile?)null, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
    }

    [Fact]
    public async Task Open_FileShorterThanItsHeader_ReturnsHeaderInvalidAndClosesIt()
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        await File.WriteAllBytesAsync(path, (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).AsSpan(0, 4095).ToArray(),
            TestContext.Current.CancellationToken);

        // Act
        var result = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_InvalidHeader_ReturnsHeaderInvalidAndClosesTheFile()
    {
        // Arrange: the magic's last byte.
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        Overwrite(path, 7, [0x0B]);

        // Act
        var result = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("magic");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_FileOfAnotherLength_ReturnsCountMismatchAndClosesTheFile()
    {
        // Arrange
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(path, bytes.AsSpan(0, bytes.Length - 1).ToArray(), TestContext.Current.CancellationToken);

        // Act
        var result = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileCountMismatchError>();
        (error.ExpectedLength, error.ActualLength).ShouldBe((bytes.LongLength, bytes.LongLength - 1));
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_InvalidMask_ReturnsHeaderInvalidAndClosesTheFile()
    {
        // Arrange: the last character of the first mask.
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        Overwrite(path, Layout(path).MasksOffset + 25, [(byte)'Z']);

        // Act
        var result = RandomAccessDayLookup.Open(path, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public void Open_MissingFile_ThrowsFileNotFoundException()
    {
        // Act & Assert
        Should.Throw<FileNotFoundException>(() => RandomAccessDayLookup.Open(_directory.File("missing.bin"), ArchiveFixtures.Day));
    }
}
