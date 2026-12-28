using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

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
        BlockDays.Overwrite(path, 7, [0x0B]);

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
        // Arrange: the last character of the first mask, with the block table and the header's checksum written anew.
        var (path, _, _) = await StoreDays.MinistryCopyAsync(_directory);
        BlockDays.Overwrite(path, BlockDays.Layout(path).MasksOffset + 25, [(byte)'Z']);
        BlockDays.RewriteChecksums(path);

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

    [Fact]
    public async Task Open_SeveralMasks_ReadsEachFromItsPlace()
    {
        // Arrange
        string[] masks = ["XX10101423YYYYYYYYYYYYYYYY", "XX10205561YYYYXXXXXXXXXXXX", "XX10901014YYYYYYYYYYYYYYYY"];
        var faker = new Faker().WithConstantSeed();
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 3), [], masks: masks);

        // Act
        using var lookup = RandomAccessDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay).Value;

        // Assert
        lookup.Info.Masks.ShouldBe(masks);
    }

    [Fact]
    public async Task Open_TableMatchesTheHeader_VerifiesTheBlocksOfTheIndexesAndTheMasks()
    {
        // Arrange: blocks 0 to 4 hold the lists (the active index starts in block 4); the indexes and the masks fill the blocks after.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var layout = BlockDays.Layout(path);

        // Act
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Assert: the opening marked the blocks it read, and no list block that no index or mask shares.
        for (var block = 0L; block < 4; block++)
            lookup.IsVerified(block).ShouldBeFalse("block " + block);
        for (var block = BlockTable.Of(layout.ActiveIndexOffset); block < layout.BlockCount; block++)
            lookup.IsVerified(block).ShouldBeTrue("block " + block);
    }

    [Fact]
    public async Task Open_MaskBlockDamaged_ReturnsBlockDamagedAndClosesTheFile()
    {
        // Arrange
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var masks = BlockDays.Layout(path).MasksOffset;
        BlockDays.Overwrite(path, masks + 3, [(byte)'Z']);

        // Act
        var result = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(DayCorruptions.BlockOf(masks));
        error.Message.ShouldContain("masks");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_TwoBlocksOfTheMasksDamaged_ReturnsTheFirstOne()
    {
        // Arrange: 160 masks (4,160 bytes) after 3 hashes start at byte 192 of a block, so the masks and the zeros after them lie in two
        // blocks; a byte of each changes.
        var masks = Enumerable.Range(0, 160).Select(i => "XX" + (10_000_000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture) + new string('Y', 16)).ToArray();
        var faker = new Faker().WithConstantSeed();
        using var day = await StoreDays.SyntheticAsync(_directory, FlatFileSamples.SortedHashes(faker, 3), [], masks: masks);
        var layout = BlockDays.Layout(day.CurrentPath);
        BlockTable.Of(layout.MasksOffset).ShouldNotBe(BlockTable.Of(layout.TableOffset - 1));
        BlockDays.Overwrite(day.CurrentPath, layout.MasksOffset + 3, [(byte)'Z']);
        BlockDays.Overwrite(day.CurrentPath, layout.TableOffset - 1, [1]);

        // Act
        var result = RandomAccessDayLookup.Open(day.CurrentPath, FlatFileSamples.SampleDay);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(DayCorruptions.BlockOf(layout.MasksOffset));
    }

    [Fact]
    public async Task Open_TableNotMatchingTheHeader_ReturnsChecksumMismatchAndClosesTheFile()
    {
        // Arrange: block 0's table entry changes, so the header's checksum no longer covers the table.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var tableOffset = BlockDays.Layout(path).TableOffset;
        var good = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        BlockDays.Overwrite(path, tableOffset, [(byte)(good[tableOffset] ^ 0x01)]);

        // Act
        var result = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        (error.Algorithm, error.Expected).ShouldBe(("XXH128", Convert.ToHexStringLower(good.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength))));
        error.Actual.ShouldBe(Convert.ToHexStringLower(DayCorruptions.HeaderChecksumOfTheTable(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken))));
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_PaddingNotZeroWithItsChecksums_ReturnsHeaderInvalidAndClosesTheFile()
    {
        // Arrange: the last byte before the table, in the padding, with the block table and the header's checksum written anew.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        BlockDays.Overwrite(path, BlockDays.Layout(path).TableOffset - 1, [1]);
        BlockDays.RewriteChecksums(path);

        // Act
        var result = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("padding");
        MappedFiles.ShouldBeReleased(path);
    }

    [Fact]
    public async Task Open_ZeroAfterTheMasksChanged_ReturnsBlockDamaged()
    {
        // Arrange: the last byte before the table, in the padding the last block covers.
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var tableOffset = BlockDays.Layout(path).TableOffset;
        BlockDays.Overwrite(path, tableOffset - 1, [1]);

        // Act
        var result = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(tableOffset - BinaryDayFormat.BlockSize);
    }

    [Fact]
    public async Task Open_IndexBlockDamaged_OpensAndLeavesOnlyThatBlockUnverified()
    {
        // Arrange: a byte of the active index in block 6 (4 KiB of it, 1,024 entries, from block 5 on).
        var (path, _, _) = await BlockDays.CreateAsync(_directory);
        var damagedBlock = BlockDays.BlockOffset(6) + 10;
        var good = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        BlockDays.Overwrite(path, damagedBlock, [(byte)(good[damagedBlock] ^ 0x01)]);

        // Act
        using var lookup = RandomAccessDayLookup.Open(path, FlatFileSamples.SampleDay).Value;

        // Assert
        (lookup.IsVerified(5), lookup.IsVerified(6), lookup.IsVerified(7)).ShouldBe((true, false, true));
    }
}
