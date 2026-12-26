using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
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
        file.Length.ShouldBe(4096 + (2 * 262_144));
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
    [InlineData("checksum")]
    public async Task ValidateAsync_ChangedByte_IsChecksumMismatch(string section)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var stored = file.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).ToArray();
        var offset = section switch
        {
            "activeList" => 4096 + 70,
            "exemptList" => (int)ReadInt64(file, BinaryDayFormat.ExemptListOffsetOffset) + 191,
            "activeIndex" => (int)ReadInt64(file, BinaryDayFormat.ActiveIndexOffsetOffset) + 262_143,
            "exemptIndex" => (int)ReadInt64(file, BinaryDayFormat.ExemptIndexOffsetOffset),
            "masks" => file.Length - 1,
            _ => BinaryDayFormat.ChecksumOffset + 31,
        };
        file[offset] ^= 0x01;

        // Act
        var result = await ValidateAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        error.Algorithm.ShouldBe("SHA-256");
        error.Expected.ShouldBe(Hex(file.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).ToArray()));
        error.Actual.ShouldBe(Hex(section == "checksum" ? stored : Recomputed(file)));
        error.Actual.ShouldNotBe(error.Expected);
    }

    [Fact]
    public async Task ValidateAsync_UnsortedAndChangedFile_ReportsTheChecksumFirst()
    {
        // Arrange: hashes 1 and 2 swapped without a new checksum.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        DayCorruptions.Swap(file, BinaryDayFormat.ActiveListOffset + WhiteListFlatFileHash.Size, BinaryDayFormat.ActiveListOffset + (2 * WhiteListFlatFileHash.Size));

        // Act
        var result = await ValidateAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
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

    [Fact]
    public async Task ValidateAsync_StreamEndingEarly_ThrowsEndOfStreamException()
    {
        // Arrange: the stream reports the full length but ends inside the active list.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        using var stream = new TrickleStream(file, 1_000, endAt: 4096 + 100);

        // Act & Assert
        await Should.ThrowAsync<EndOfStreamException>(() => BinaryDayValidator.ValidateAsync(stream, SampleDay, TestContext.Current.CancellationToken));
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
        var mismatches = await SweepAsync(day, DayCorruptions.HeaderFieldChanges(day).Concat(DayCorruptions.LayoutChanges(day)));

        // Assert
        mismatches.ShouldBeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_IndexListOrMaskChanged_ReturnsTheSectionsError()
    {
        // Arrange: index entries moved or swapped inside their list, hashes swapped and masks changed (DayCorruptions.BodyChanges).
        var faker = new Faker().WithConstantSeed();
        var day = await DayCorruptions.CreateAsync(faker);

        // Act
        var mismatches = await SweepAsync(day, DayCorruptions.BodyChanges(day));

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

    private static byte[] Recomputed(byte[] file)
    {
        var copy = (byte[])file.Clone();
        DayCorruptions.RewriteChecksum(copy);
        return copy.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength).ToArray();
    }
}
