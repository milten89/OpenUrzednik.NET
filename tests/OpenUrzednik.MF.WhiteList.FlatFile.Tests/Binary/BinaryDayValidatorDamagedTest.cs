using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary.BinaryDayValidatorTest;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The check of a file with damaged blocks (#553). FileAsync(faker, 5_000, 4_200) lays out as: the active list in blocks 0 to 78 (hash
// 5,000 ends at 4096 + 320,000), the exempt list from offset 324,096 in block 78 to 592,896 in block 143, the active index in blocks
// 143 to 207, the exempt index in blocks 207 to 271, the masks from 1,117,184 in block 271, and the table at 1,118,208. A class of its own,
// with BinaryDayValidatorTest's helpers, so that the mutation shard of BinaryDayValidator.cs doesn't run these tests and the shard of
// BinaryDayValidator.Damaged.cs runs only these (ADR-0028).
public sealed class BinaryDayValidatorDamagedTest
{
    [Fact]
    public async Task ValidateDamagedAsync_FileWithoutDamage_ReturnsTheDayWithNoDamagedBlocks()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 5_000, exempt: 4_200);

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.Date.ShouldBe(SampleDay);
        result.Value.TransformationCount.ShouldBe(5000);
        result.Value.ActiveCount.ShouldBe(5_000);
        result.Value.ExemptCount.ShouldBe(4_200);
        result.Value.Masks.ShouldBe([Mask, "XX10202525YYYYYYYYYYYYYYYY"]);
        result.Value.DamagedBlocks.ShouldBeEmpty();
    }

    [Fact]
    public async Task ValidateDamagedAsync_DamagedListAndIndexBlocks_RecordsThemInOrder()
    {
        // Arrange: the first block, two consecutive blocks of the active list, the block both lists share, a block of the exempt list,
        // a block of each index and the last block before the one the masks start in.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 5_000, exempt: 4_200);
        long[] blocks = [0, 10, 11, 78, 100, 150, 220, 270];
        foreach (var block in blocks)
            file[BlockTable.Offset(block) + 1_000] ^= 0x01;

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.DamagedBlocks.ShouldBe(blocks);
        result.Value.ActiveCount.ShouldBe(5_000);
        result.Value.ExemptCount.ShouldBe(4_200);
        result.Value.Masks.ShouldBe([Mask, "XX10202525YYYYYYYYYYYYYYYY"]);
    }

    [Fact]
    public async Task ValidateDamagedAsync_NoMasksAndIndexesEndingAtABlock_RecordsTheLastBlock()
    {
        // Arrange: empty lists and no masks, so the exempt index ends at the table and the last block (127) holds no mask or zeros.
        var file = await FileAsync([], []);
        file[(int)ReadInt64(file, BinaryDayFormat.TableOffsetOffset) - 1] ^= 0x01;

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.DamagedBlocks.ShouldBe([127L]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateDamagedAsync_UnsortedListWithItsChecksums_IsNotSortedUnlessABlockIsDamaged(bool damagedBlock)
    {
        // Arrange: the active list's second hash is a copy of its first, with new checksums; with a damaged block (100, in the exempt
        // list) the order of the lists and the indexes isn't checked, without one the day is checked as ValidateAsync checks it.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 5_000, exempt: 4_200);
        file.AsSpan(BinaryDayFormat.ActiveListOffset, 64).CopyTo(file.AsSpan(BinaryDayFormat.ActiveListOffset + 64));
        DayCorruptions.RewriteChecksum(file);
        if (damagedBlock)
            file[BlockTable.Offset(100) + 1_000] ^= 0x01;

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        if (damagedBlock)
            result.Value.DamagedBlocks.ShouldBe([100L]);
        else
            result.Errors.Single().ShouldBeOfType<WhiteListFlatFileNotSortedError>().List.ShouldBe(WhiteListFlatFileList.Active);
    }

    [Theory]
    [InlineData(BinaryDayFormat.ActiveIndexOffsetOffset, "activeIndex")]
    [InlineData(BinaryDayFormat.ExemptIndexOffsetOffset, "exemptIndex")]
    public async Task ValidateDamagedAsync_IndexNotOfTheListWithoutDamagedBlocks_IsHeaderInvalid(int offsetField, string field)
    {
        // Arrange: the last bucket start moved, with a new checksum, as in ValidateAsync's test.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[(int)ReadInt64(file, offsetField) + 262_140] ^= 0x01;
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe(field);
    }

    [Theory]
    [InlineData(1_117_184 - 10)]
    [InlineData(1_117_184 + 30)]
    [InlineData(1_118_208 - 1)]
    public async Task ValidateDamagedAsync_DamagedBlockOfTheMasks_IsBlockDamagedAtIt(int offset)
    {
        // Arrange: the exempt index's end in the block the masks start in, a mask, and the zeros before the table, all in block 271.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker, active: 5_000, exempt: 4_200);
        ReadInt64(file, BinaryDayFormat.MasksOffsetOffset).ShouldBe(1_117_184);
        file[10_000] ^= 0x01;
        file[offset] ^= 0x01;

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileBlockDamagedError>().Offset.ShouldBe(BlockTable.Offset(271));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task ValidateDamagedAsync_PaddingNotZeroWithItsChecksums_IsHeaderInvalidPadding(int fromTheTable)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        BinaryDayHeader.TryRead(file.AsSpan(0, BinaryDayFormat.HeaderLength), out var header).ShouldBeNull();
        var layout = header.Layout;
        file[fromTheTable == 1 ? layout.TableOffset - 1 : layout.MasksEnd] = 0x20;
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("padding");
    }

    [Fact]
    public async Task ValidateDamagedAsync_InvalidMaskWithItsChecksums_IsHeaderInvalidMasks()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[(int)ReadInt64(file, BinaryDayFormat.MasksOffsetOffset) + 51] = (byte)'Z';
        DayCorruptions.RewriteChecksum(file);

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("tableFirst")]
    [InlineData("tableLast")]
    public async Task ValidateDamagedAsync_ChangedChecksumOrTable_IsChecksumMismatch(string section)
    {
        // Arrange: a damaged block too, which the table can no longer vouch for.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        var offset = section switch
        {
            "checksum" => BinaryDayFormat.ChecksumOffset + 15,
            "tableFirst" => (int)ReadInt64(file, BinaryDayFormat.TableOffsetOffset),
            _ => file.Length - 1,
        };
        file[offset] ^= 0x01;
        file[BinaryDayFormat.ActiveListOffset] ^= 0x01;

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        error.Algorithm.ShouldBe("XXH128");
        error.Message.ShouldBe("The binary day file's header and block table don't match their XXH128.");
    }

    [Fact]
    public async Task ValidateDamagedAsync_ChangedTable_FailsBeforeItReadsABlock()
    {
        // Arrange: reads of up to 1 MiB, so the header and the table take one read each.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[file.Length - 1] ^= 0x01;
        using var stream = new TrickleStream(file, 1 << 20);

        // Act
        var result = await BinaryDayValidator.ValidateDamagedAsync(stream, SampleDay, secondThread: false, TestContext.Current.CancellationToken);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();
        stream.Reads.ShouldBe(2);
    }

    [Fact]
    public async Task ValidateDamagedAsync_HeaderOfZeros_IsHeaderInvalidMagic()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file.AsSpan(0, BinaryDayFormat.HeaderLength).Clear();

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("magic");
    }

    [Fact]
    public async Task ValidateDamagedAsync_OtherDay_IsDateMismatch()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);

        // Act
        var result = await ValidateDamagedAsync(file, SampleDay.AddDays(1));

        // Assert
        var error = result.Errors.Single().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        error.ExpectedDate.ShouldBe(SampleDay.AddDays(1).ToPublicDate());
        error.ActualDate.ShouldBe(SampleDay.ToPublicDate());
    }

    [Fact]
    public async Task ValidateDamagedAsync_LengthNotAsCounted_IsCountMismatch()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var file = (await FileAsync(faker)).Concat(new byte[1]).ToArray();

        // Act
        var result = await ValidateDamagedAsync(file);

        // Assert
        result.Errors.Single().ShouldBeOfType<WhiteListFlatFileCountMismatchError>().ActualLength.ShouldBe(file.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidateDamagedAsync_InASynchronizationContext_NeverResumesOnIt(bool secondThread)
    {
        // Arrange: library code awaits with ConfigureAwait(false), as BinaryDayValidatorTest's ValidateAsync test checks; each run makes
        // one read late. The header and the table come first (#553), then the body as ValidateAsync reads it; a damaged block too.
        var faker = new Faker().WithConstantSeed();
        var file = await FileAsync(faker);
        file[BinaryDayFormat.ActiveListOffset] ^= 0x01;
        var counting = new YieldSchedule(0);
        using (var stream = new YieldingStream(new MemoryStream(file), counting))
            (await BinaryDayValidator.ValidateDamagedAsync(stream, SampleDay, secondThread, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        for (var yieldAt = 1; yieldAt <= counting.Calls; yieldAt++)
        {
            var schedule = new YieldSchedule(yieldAt);
            using var stream = new YieldingStream(new MemoryStream(file), schedule);
            Task<OpenUrzednikResult<BinaryDayInfo>>? validate = null;

            // Act
            var posts = await CountingSynchronizationContext.CountPostsAsync(
                () => validate = BinaryDayValidator.ValidateDamagedAsync(stream, SampleDay, secondThread, TestContext.Current.CancellationToken));

            // Assert
            posts.ShouldBe(0, Invariant($"read {yieldAt} of {counting.Calls}"));
            (await validate!).Value.DamagedBlocks.ShouldBe([0L]);
        }

        counting.Calls.ShouldBeGreaterThan(8);
    }

    // Both paths, as ValidateAsync's tests run them; they must report the same, damaged blocks included. Returns the second thread's.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateDamagedAsync(byte[] file, DateOnly? expected = null)
    {
        var oneThread = await ValidateDamagedAsync(file, secondThread: false, expected);
        var twoThreads = await ValidateDamagedAsync(file, secondThread: true, expected);
        ShouldBeTheSame(twoThreads, oneThread);
        if (oneThread.IsSuccess)
            twoThreads.Value.DamagedBlocks.ShouldBe(oneThread.Value.DamagedBlocks);
        return twoThreads;
    }

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateDamagedAsync(byte[] file, bool secondThread, DateOnly? expected)
    {
        using var stream = new MemoryStream(file);
        return await BinaryDayValidator.ValidateDamagedAsync(stream, expected ?? SampleDay, secondThread, TestContext.Current.CancellationToken);
    }
}
