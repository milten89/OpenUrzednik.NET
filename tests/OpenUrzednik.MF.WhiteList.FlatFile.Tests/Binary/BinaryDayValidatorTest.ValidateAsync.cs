using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayValidatorTest
{
    [Fact]
    public async Task ValidateAsync_FileTheDecoderWrote_ReturnsTheDay()
    {
        // Arrange: more hashes than one read of the validator (4,096).
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 5_000, exempt: 4_200);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Date.ShouldBe(SampleDay);
        result.Value.TransformationCount.ShouldBe(5000);
        result.Value.ActiveCount.ShouldBe(5_000);
        result.Value.ExemptCount.ShouldBe(4_200);
        result.Value.Masks.ShouldBe([Mask, "XX10202525YYYYYYYYYYYYYYYY"]);
    }

    [Fact]
    public async Task ValidateAsync_EmptyListsAndNoMasks_ReturnsTheDay()
    {
        // Arrange
        var file = await FileAsync([], []);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ActiveCount.ShouldBe(0);
        result.Value.Masks.ShouldBeEmpty();
        // The indexes end at a multiple of 4096: 128 blocks, then their table.
        file.Length.ShouldBe(4096 + (2 * 262_144) + (128 * 8));
    }

    [Fact]
    public async Task ValidateAsync_ExpectedDateWithTimeOfDay_ComparesTheDay()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);

        // Act
        var result = await ValidateAsync(file, DateOnly.FromDateTime(new DateTime(2026, 12, 12, 18, 30, 0)));

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4095)]
    public async Task ValidateAsync_ShorterThanTheHeader_IsHeaderInvalid(int length)
    {
        // Act
        var result = await ValidateAsync(new byte[length]);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("headerLength");
    }

    [Fact]
    public async Task ValidateAsync_HeaderOfZeros_IsHeaderInvalidMagic()
    {
        // Act
        var result = await ValidateAsync(new byte[4096]);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("magic");
    }

    [Fact]
    public async Task ValidateAsync_OtherDay_IsDateMismatch()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);

        // Act
        var result = await ValidateAsync(file, new DateOnly(2026, 12, 13));

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        error.ExpectedDate.ShouldBe(new DateTime(2026, 12, 13));
        error.ActualDate.ShouldBe(new DateTime(2026, 12, 12));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task ValidateAsync_LengthNotAsCounted_IsCountMismatch(int change)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var valid = await FileAsync(faker);
        var file = new byte[valid.Length + change];
        Array.Copy(valid, file, Math.Min(valid.Length, file.Length));

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileCountMismatchError>();
        error.ActiveCount.ShouldBe(5);
        error.ExemptCount.ShouldBe(3);
        error.MaskCount.ShouldBe(2);
        error.ExpectedLength.ShouldBe(valid.Length);
        error.ActualLength.ShouldBe(file.Length);
    }

    [Theory]
    [InlineData("activeList")]
    [InlineData("exemptList")]
    [InlineData("activeIndex")]
    [InlineData("exemptIndex")]
    [InlineData("masks")]
    [InlineData("zeros")]
    public async Task ValidateAsync_ChangedByteBeforeTheTable_IsBlockDamagedAtItsBlock(string section)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var offset = section switch
        {
            "activeList" => 4096 + 70,
            "exemptList" => (int)ReadInt64(file, BinaryDayFormat.ExemptListOffsetOffset) + 191,
            "activeIndex" => (int)ReadInt64(file, BinaryDayFormat.ActiveIndexOffsetOffset) + 262_143,
            "exemptIndex" => (int)ReadInt64(file, BinaryDayFormat.ExemptIndexOffsetOffset),
            "masks" => (int)ReadInt64(file, BinaryDayFormat.MasksOffsetOffset) + 51,
            _ => (int)ReadInt64(file, BinaryDayFormat.TableOffsetOffset) - 1,
        };
        file[offset] ^= 0x01;

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>();
        error.Offset.ShouldBe(DayCorruptions.BlockOf(offset));
        (error.Offset % 4096).ShouldBe(0);
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("tableFirst")]
    [InlineData("tableLast")]
    public async Task ValidateAsync_ChangedChecksumOrTable_IsChecksumMismatch(string section)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var stored = file.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).ToArray();
        var offset = section switch
        {
            "checksum" => BinaryDayFormat.ChecksumOffset + 15,
            "tableFirst" => (int)ReadInt64(file, BinaryDayFormat.TableOffsetOffset),
            _ => file.Length - 1,
        };
        file[offset] ^= 0x01;

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        error.Algorithm.ShouldBe("XXH128");
        error.Expected.ShouldBe(Hex(file.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).ToArray()));
        error.Actual.ShouldBe(Hex(section == "checksum" ? stored : DayCorruptions.HeaderChecksumOfTheTable(file)));
        error.Actual.ShouldNotBe(error.Expected);
    }

    [Fact]
    public async Task ValidateAsync_TableAndHeaderChecksumWrittenAnew_ReturnsTheDay()
    {
        // Arrange: the reference of the table and the header's checksum (DayCorruptions.RewriteChecksum) gives the writer's bytes.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var copy = (byte[])file.Clone();
        var tableOffset = (int)ReadInt64(copy, BinaryDayFormat.TableOffsetOffset);
        copy.AsSpan(tableOffset).Clear();
        copy.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).Clear();

        // Act
        DayCorruptions.RewriteChecksum(copy);

        // Assert
        copy.ShouldBe(file);
        (await ValidateAsync(copy)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task ValidateAsync_PaddingNotZeroWithItsChecksums_IsHeaderInvalidPadding(int fromTheTable)
    {
        // Arrange: the first or the last byte of the zeros between the masks and the table, with the checksums written anew.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        BinaryDayHeader.TryRead(file.AsSpan(0, BinaryDayFormat.HeaderLength), out var header).ShouldBeNull();
        var layout = header.Layout;
        file[fromTheTable == 1 ? layout.TableOffset - 1 : layout.MasksEnd] = 0x20;
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("padding");
    }

    [Fact]
    public async Task ValidateAsync_UnsortedAndChangedFile_ReportsTheDamagedBlockFirst()
    {
        // Arrange: hashes 1 and 2 swapped without new checksums.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        DayCorruptions.Swap(file, BinaryDayFormat.ActiveListOffset + WhiteListFlatFileHash.Size, BinaryDayFormat.ActiveListOffset + (2 * WhiteListFlatFileHash.Size));

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BinaryDayFormat.ActiveListOffset);
    }

    [Fact]
    public async Task ValidateAsync_DamagedBlockAndDamagedTable_ReportsTheTableFirst()
    {
        // Arrange: a byte of the active list and a byte of the table changed.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[BinaryDayFormat.ActiveListOffset] ^= 0x01;
        file[file.Length - 1] ^= 0x01;

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
    }

    [Fact]
    public async Task ValidateAsync_TwoDamagedBlocks_ReportsTheFirst()
    {
        // Arrange: a byte of the exempt index and, later, of the masks changed.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var first = (int)ReadInt64(file, BinaryDayFormat.ExemptIndexOffsetOffset) + 5000;
        file[first] ^= 0x01;
        file[(int)ReadInt64(file, BinaryDayFormat.MasksOffsetOffset)] ^= 0x01;

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(DayCorruptions.BlockOf(first));
    }

    [Theory]
    [InlineData(true, WhiteListFlatFileList.Active, 2)]
    [InlineData(false, WhiteListFlatFileList.Exempt, 1)]
    public async Task ValidateAsync_UnsortedList_IsNotSortedWithThePosition(bool active, WhiteListFlatFileList list, long index)
    {
        // Arrange: the hashes at index - 1 and index swapped, with a new checksum; the prefix counts, so the index, stay valid.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var start = active ? BinaryDayFormat.ActiveListOffset : (int)ReadInt64(file, BinaryDayFormat.ExemptListOffsetOffset);
        DayCorruptions.Swap(file, start + (int)((index - 1) * WhiteListFlatFileHash.Size), start + (int)(index * WhiteListFlatFileHash.Size));
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileNotSortedError>();
        error.List.ShouldBe(list);
        error.Index.ShouldBe(index);
    }

    [Theory]
    [InlineData(true, WhiteListFlatFileList.Active, 4_096)]
    [InlineData(true, WhiteListFlatFileList.Active, 8_192)]
    [InlineData(false, WhiteListFlatFileList.Exempt, 4_096)]
    [InlineData(false, WhiteListFlatFileList.Exempt, 8_000)]
    public async Task ValidateAsync_UnsortedAcrossReads_IsNotSortedWithThePosition(bool active, WhiteListFlatFileList list, long index)
    {
        // Arrange: lists of three reads each (4,096 hashes a read), the hash at index - 1 and the one at index swapped (the first hash of
        // a read and the last one of the read before it, or two inside one read), with a new checksum.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 9_000, exempt: 9_000);
        var start = active ? BinaryDayFormat.ActiveListOffset : (int)ReadInt64(file, BinaryDayFormat.ExemptListOffsetOffset);
        DayCorruptions.Swap(file, start + (int)((index - 1) * WhiteListFlatFileHash.Size), start + (int)(index * WhiteListFlatFileHash.Size));
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileNotSortedError>();
        error.List.ShouldBe(list);
        error.Index.ShouldBe(index);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateAsync_ReadFailing_ThrowsTheIOException(bool secondThread)
    {
        // Arrange: the read fails inside the exempt list, after chunks of the active list were handed to the checks.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 9_000, exempt: 9_000);
        var failure = new IOException("disk");
        using var stream = new TrickleStream(file, 100_000, failure: failure, failAt: BinaryDayFormat.ActiveListOffset + (9_000L * WhiteListFlatFileHash.Size) + 1_000);

        // Act & Assert
        var thrown = await Should.ThrowAsync<IOException>(() => BinaryDayValidator.ValidateAsync(stream, SampleDay, secondThread, TestContext.Current.CancellationToken));
        thrown.ShouldBeSameAs(failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateAsync_CanceledInsideTheLists_ThrowsOperationCanceledException(bool secondThread)
    {
        // Arrange: the token is canceled by the read that fills the second chunk.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 9_000, exempt: 9_000);
        using var source = new CancellationTokenSource();
        using var stream = new CancelingStream(file, source, cancelAtRead: 3);

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => BinaryDayValidator.ValidateAsync(stream, SampleDay, secondThread, source.Token));
    }

    [Theory]
    [InlineData(BinaryDayFormat.ActiveIndexOffsetOffset, "activeIndex")]
    [InlineData(BinaryDayFormat.ExemptIndexOffsetOffset, "exemptIndex")]
    public async Task ValidateAsync_IndexNotOfTheList_IsHeaderInvalid(int offsetField, string field)
    {
        // Arrange: the last bucket start moved, with a new checksum.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[(int)ReadInt64(file, offsetField) + 262_140] ^= 0x01;
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe(field);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task ValidateAsync_InvalidMask_IsHeaderInvalidMasks(int position)
    {
        // Arrange: a character of the masks section changed to Z, with a new checksum.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[(int)ReadInt64(file, BinaryDayFormat.MasksOffsetOffset) + position] = (byte)'Z';
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateAsync_StreamEndingEarly_ThrowsEndOfStreamException(bool secondThread)
    {
        // Arrange: the stream reports the full length but ends inside the active list.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        using var stream = new TrickleStream(file, 1_000, endAt: 4096 + 100);

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(() => BinaryDayValidator.ValidateAsync(stream, SampleDay, secondThread, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ValidateAsync_HeaderBitFlipped_ReturnsTheErrorOfItsField()
    {
        // Arrange: every bit of the fields, a sample of the checksum and the reserved bytes (DayCorruptions.HeaderFlips), each flipped
        // in place and back, without a new checksum.
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);
        var file = day.File;
        var mismatches = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var allowed = new HashSet<string>(StringComparer.Ordinal);

        // Act
        foreach (var (offset, bit) in DayCorruptions.HeaderFlips())
        {
            file[offset] ^= bit;
            var name = DayCorruptions.FlipName(offset, bit);
            var result = default(OpenUrzednikResult<BinaryDayInfo>);
            await Should.NotThrowAsync(async () => result = await ValidateAsync(file), name);
            var outcome = DayCorruptions.Outcome(result);
            file[offset] ^= bit;
            var outcomes = DayCorruptions.HeaderFlipOutcomes(offset);
            allowed.UnionWith(outcomes);
            seen.Add(outcome);
            if (!outcomes.Contains(outcome))
                mismatches.Add(name + ": " + outcome);
        }

        // Assert: each case ends in an outcome of its field, and the sweep reaches every outcome a field allows.
        mismatches.ShouldBeEmpty();
        seen.ShouldBe(allowed, ignoreOrder: true);
        (await ValidateAsync(file)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ValidateAsync_CutOrExtended_ReturnsTheErrorOfTheLengthOrTheDay()
    {
        // Arrange: cut at each section boundary and one byte either side (the whole file among them), every 32,771 bytes, and one byte
        // longer.
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);

        // Act
        var mismatches = await SweepAsync(day, DayCorruptions.Truncations(day));

        // Assert
        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_HeaderFieldChangedWithItsChecksum_ReturnsTheFieldsErrorOrTheDay()
    {
        // Arrange: each field out of range, out of step with the counts, or with its whole layout; and values the format allows.
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);

        // Act
        var mismatches = await SweepAsync(day, DayCorruptions.HeaderFieldChanges(day).Concat(DayCorruptions.LayoutChanges())
            .Concat(DayCorruptions.MovedSections(day)));

        // Assert
        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_IndexListOrMaskChanged_ReturnsTheSectionsError()
    {
        // Arrange: index entries moved or swapped inside their list, hashes swapped and masks changed, with the checksums written anew
        // (DayCorruptions.BodyChanges), and bytes of the lists and the masks changed without them (DayCorruptions.BlockDamages).
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);

        // Act
        var mismatches = await SweepAsync(day, DayCorruptions.BodyChanges(day).Concat(DayCorruptions.BlockDamages(day)));

        // Assert
        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_MostMasksTheLimitsAllow_ReturnsTheDay()
    {
        // Arrange: the writer and the validator each move the masks through one buffer of an index's length.
        var masks = Enumerable.Range(0, FlatFileLimits.MaxMaskCount).Select(MaskOf).ToArray();
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        using (var writer = new BinaryDayWriter(path, static stream => stream))
        {
            writer.BeginActive();
            writer.BeginExempt();
            await writer.CompleteAsync(SampleDay, 5000, masks, TestContext.Current.CancellationToken);
        }

        var file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        // Act
        var result = await ValidateAsync(file);

        // Assert: the invariant both buffers rely on, and a day at the limit, whose masks the disk store's mapped lookup reads back too.
        (FlatFileLimits.MaxMaskCount * BinaryDayFormat.MaskLength).ShouldBeLessThanOrEqualTo(BinaryDayFormat.IndexLength);
        result.IsSuccess.ShouldBeTrue();
        result.Value.Masks.SequenceEqual(masks).ShouldBeTrue();
        using var mapped = MappedDayLookup.Open(path, SampleDay).Value;
        mapped.Info.Masks.SequenceEqual(masks).ShouldBeTrue();
    }
}
