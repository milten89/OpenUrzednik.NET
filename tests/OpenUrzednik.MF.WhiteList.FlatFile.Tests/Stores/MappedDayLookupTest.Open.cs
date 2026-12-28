using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class MappedDayLookupTest
{
    [Fact]
    public async Task Open_DayItsFileHolds_KeepsTheView()
    {
        // Arrange
        using var day = await StoreDays.MinistryAsync(_directory);
        using var view = MappedView.Open(day.CurrentPath, 1)!;

        // Act
        var result = MappedDayLookup.Open(view, ArchiveFixtures.Day);

        // Assert
        using var lookup = result.Value;
        view.IsDisposed.ShouldBeFalse();
        lookup.FileLength.ShouldBe(view.Length);
    }

    [Fact]
    public async Task Open_SeveralMasks_ReadsEachFromItsPlace()
    {
        // Arrange
        string[] masks = ["XX10101423YYYYYYYYYYYYYYYY", "XX10205561YYYYXXXXXXXXXXXX", "XX10901014YYYYYYYYYYYYYYYY"];
        var faker = new Faker().WithConstantSeed();
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 3), [], masks: masks);

        // Act
        using var lookup = MappedDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay).Value;

        // Assert
        lookup.Info.Masks.ShouldBe(masks);
    }

    [Fact]
    public async Task Open_OtherDay_UnmapsTheView()
    {
        // Arrange
        using var day = await StoreDays.MinistryAsync(_directory);
        using var view = MappedView.Open(day.CurrentPath, 1)!;

        // Act
        var result = MappedDayLookup.Open(view, ArchiveFixtures.Day.AddDays(1));

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        view.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public void Open_NoView_ReturnsHeaderInvalid()
    {
        // Act
        var result = MappedDayLookup.Open((MappedView?)null, ArchiveFixtures.Day);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
    }

    [Fact]
    public async Task Open_TableMatchesTheHeader_VerifiesOnlyTheBlocksOfTheMasks()
    {
        // Arrange
        var (path, _, _) = await BlockDays.CreateAsync(_directory);

        // Act
        using var lookup = MappedDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Assert: the opening checked the blocks of the masks, but marks only what a lookup reads through Ensure.
        lookup.IsVerified(0).ShouldBeFalse();
        lookup.IsVerified(Layout(path).BlockCount - 1).ShouldBeTrue();
    }

    [Fact]
    public async Task Open_MaskBlockDamaged_ReturnsBlockDamagedAndUnmapsTheFile()
    {
        // Arrange
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var masks = Layout(path).MasksOffset;
        Overwrite(path, masks + 3, [(byte)'Z']);

        // Act
        var result = MappedDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(DayCorruptions.BlockOf(masks));
        error.Message.ShouldContain("masks");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_TableNotMatchingTheHeader_ReturnsChecksumMismatchAndUnmapsTheFile()
    {
        // Arrange: block 0's table entry changes, so the header's checksum no longer covers the table.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var tableOffset = Layout(path).TableOffset;
        var good = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Overwrite(path, tableOffset, [(byte)(good[tableOffset] ^ 0x01)]);

        // Act
        var result = MappedDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        (error.Algorithm, error.Expected).ShouldBe(("XXH128", Convert.ToHexStringLower(good.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength))));
        error.Actual.ShouldBe(Convert.ToHexStringLower(DayCorruptions.HeaderChecksumOfTheTable(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))));
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_PaddingNotZeroWithItsChecksums_ReturnsHeaderInvalidAndUnmapsTheFile()
    {
        // Arrange: the last byte before the table, in the padding, with the block table and the header's checksum written anew.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        Overwrite(path, Layout(path).TableOffset - 1, [1]);
        BlockDays.RewriteChecksums(path);

        // Act
        var result = MappedDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("padding");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_ZeroAfterTheMasksChanged_ReturnsBlockDamaged()
    {
        // Arrange: the last byte before the table, in the padding the last block covers.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var tableOffset = Layout(path).TableOffset;
        Overwrite(path, tableOffset - 1, [1]);

        // Act
        var result = MappedDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(tableOffset - BinaryDayFormat.BlockSize);
    }
}
