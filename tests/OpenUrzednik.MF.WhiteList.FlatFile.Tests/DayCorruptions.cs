using System.Buffers.Binary;
using System.Globalization;
using System.IO.Hashing;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// The corruption sweep of the binary day file (#499): a small valid day (50 active hashes, 20 exempt, 3 masks), damaged copies of it and
/// the outcomes each may have. Every case goes through <see cref="BinaryDayValidator.ValidateAsync"/>, and a subset of them through the
/// disk store's <see cref="WhiteListFlatFileDiskStore.FindAsync"/>; each must end in a typed error or the reference answer, never another
/// exception.
/// </summary>
/// <remarks>
/// The day is about 530 KB (the header, two indexes of 256 KiB, the lists, the block table), so a case that gets past the header costs
/// a pass over the whole file, and a store case also a file written and mapped. The cases are therefore chosen, not exhaustive over the
/// file: every bit of the header's fields, a sample of the checksum and the reserved bytes, each section boundary, a stride of
/// truncations, and the header, index, list and mask changes that reach each check. The mutation shards re-run these tests for every
/// mutant they cover (ADR-0028), so the store runs a smaller set: the header bits whose case gets past the header check it shares with the
/// validator (<see cref="SampledHeaderFlips"/>), the cuts to the lengths it tells apart (<see cref="StoreTruncations"/>), of the header
/// changes only those that pass that check (<see cref="LayoutChanges"/>), and damaged blocks (<see cref="BlockDamages"/>). Changes
/// behind the header with the checksums written anew (<see cref="BodyChanges"/>, <see cref="MovedSections"/>) are a deliberate rewrite,
/// which the store's per-block check doesn't claim to catch (#506): only the validator's whole check runs them.
/// </remarks>
internal static class DayCorruptions
{
    internal const int ActiveCount = 50;
    internal const int ExemptCount = 20;

    /// <summary>The outcome of a valid file: the validator returns the day, the store the reference answer for every probe.</summary>
    internal const string Valid = "valid";

    internal const string ChecksumMismatch = "checksum mismatch";
    internal const string BlockDamaged = "block damaged";
    internal const string DateMismatch = "date mismatch";
    internal const string CountMismatch = "count mismatch";

    /// <summary>The days' masks: one of each kind of character.</summary>
    internal static readonly string[] DayMasks = [Mask, "XX10202525YYYYYYYYYYYYYYYY", "XX12345678901234567890YYYY"];

    // The header's fields as (name, offset, length, the outcome of the field's own check, the outcomes of a value that stays in range):
    // a value the field's check accepts is seen by the first later check (another day, offsets or a length that no longer follow from the
    // counts, the checksum). A mask count that moves the masks' end inside its block keeps the table's place, so the checksum sees it.
    private static readonly (string Name, int Offset, int Length, string Invalid, string[] InRange)[] Fields =
    [
        ("magic", 0, 8, HeaderInvalid("magic"), []),
        ("version", BinaryDayFormat.VersionOffset, 4, HeaderInvalid("version"), []),
        ("headerLength", BinaryDayFormat.HeaderLengthOffset, 4, HeaderInvalid("headerLength"), []),
        ("date", BinaryDayFormat.DateOffset, 4, HeaderInvalid("date"), [DateMismatch]),
        ("transformationCount", BinaryDayFormat.TransformationCountOffset, 4, HeaderInvalid("transformationCount"), [ChecksumMismatch]),
        ("activeCount", BinaryDayFormat.ActiveCountOffset, 8, HeaderInvalid("activeCount"), [HeaderInvalid("offsets")]),
        ("exemptCount", BinaryDayFormat.ExemptCountOffset, 8, HeaderInvalid("exemptCount"), [HeaderInvalid("offsets")]),
        ("maskCount", BinaryDayFormat.MaskCountOffset, 4, HeaderInvalid("maskCount"), [HeaderInvalid("offsets"), ChecksumMismatch]),
        ("maskLength", BinaryDayFormat.MaskLengthOffset, 4, HeaderInvalid("maskLength"), []),
        ("activeListOffset", BinaryDayFormat.ActiveListOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("exemptListOffset", BinaryDayFormat.ExemptListOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("activeIndexOffset", BinaryDayFormat.ActiveIndexOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("exemptIndexOffset", BinaryDayFormat.ExemptIndexOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("masksOffset", BinaryDayFormat.MasksOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("fileLength", BinaryDayFormat.FileLengthOffset, 8, HeaderInvalid("fileLength"), []),
        ("tableOffset", BinaryDayFormat.TableOffsetOffset, 8, HeaderInvalid("offsets"), []),
        ("blockCount", BinaryDayFormat.BlockCountOffset, 8, HeaderInvalid("blockCount"), []),
        ("blockSize", BinaryDayFormat.BlockSizeOffset, 4, HeaderInvalid("blockSize"), []),
        ("checksum", BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength, ChecksumMismatch, []),
    ];

    /// <summary>The key of a <see cref="WhiteListFlatFileHeaderInvalidError"/> for its field.</summary>
    internal static string HeaderInvalid(string field) => "header invalid: " + field;

    /// <summary>The key of a <see cref="WhiteListFlatFileNotSortedError"/> for its list.</summary>
    internal static string NotSorted(WhiteListFlatFileList list) => "not sorted: " + list;

    /// <summary><see cref="Valid"/>, or the key of the result's single error; anything else names itself, so it matches no outcome.</summary>
    internal static string Outcome<T>(OpenUrzednikResult<T> result)
    {
        if (result.IsSuccess)
            return Valid;
        if (result.Errors.Count != 1)
            return result.Errors.Count.ToString(CultureInfo.InvariantCulture) + " errors";

        return result.Errors[0] switch
        {
            WhiteListFlatFileHeaderInvalidError error => HeaderInvalid(error.Field),
            WhiteListFlatFileDateMismatchError => DateMismatch,
            WhiteListFlatFileCountMismatchError => CountMismatch,
            WhiteListFlatFileChecksumMismatchError => ChecksumMismatch,
            WhiteListFlatFileNotSortedError error => NotSorted(error.List),
            WhiteListFlatFileBlockDamagedError => BlockDamaged,
            var error => "unexpected " + error.GetType().Name,
        };
    }

    /// <summary>The valid day, written by the decoder.</summary>
    internal static async Task<SweepDay> CreateAsync(Faker faker)
    {
        var active = SortedHashes(faker, ActiveCount);
        var exempt = SortedHashes(faker, ExemptCount);
        var absent = SortedHashes(faker, 8);
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        await DecodeAsync(MinistryJson(active, exempt, masks: Masks(DayMasks)), path);
        var file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        BinaryDayHeader.TryRead(file.AsSpan(0, BinaryDayFormat.HeaderLength), out var header).ShouldBeNull();
        return new SweepDay(file, active, exempt, absent, header.Layout);
    }

    /// <summary>
    /// The outcomes a flipped bit at <paramref name="offset"/> of the header may have, without a new checksum: the field's own error, or
    /// for a value that stays in range, the first check that sees it (another day, offsets or a length that no longer follow from the
    /// counts, the checksum).
    /// </summary>
    internal static string[] HeaderFlipOutcomes(int offset)
    {
        foreach (var (_, start, length, invalid, inRange) in Fields)
        {
            if (offset >= start && offset < start + length)
                return [invalid, .. inRange];
        }

        return [HeaderInvalid("reserved")];
    }

    /// <summary>
    /// The header bits the validator sweeps: every bit of the fields before the checksum; the first and the last checksum byte and two
    /// between them (the 16 bytes are compared as a whole, and each case costs a full read of the file); and the first two reserved bytes,
    /// 4095 and every 61st between them (a rotating bit; any non-zero byte fails the same loop).
    /// </summary>
    internal static IEnumerable<(int Offset, byte Bit)> HeaderFlips()
    {
        for (var offset = 0; offset < BinaryDayFormat.ChecksumOffset; offset++)
        {
            for (var bit = 0; bit < 8; bit++)
                yield return (offset, (byte)(1 << bit));
        }

        yield return (BinaryDayFormat.ChecksumOffset, 0x01);
        yield return (BinaryDayFormat.ChecksumOffset + 5, 0x08);
        yield return (BinaryDayFormat.ChecksumOffset + 10, 0x20);
        yield return (BinaryDayFormat.ReservedOffset - 1, 0x80);

        foreach (var offset in ReservedSample())
            yield return (offset, (byte)(1 << (offset % 8)));
    }

    /// <summary>
    /// The header bits the store sweeps: the lowest bit of the date, the rounds, each count and the checksum (the value stays in range
    /// and reaches the store's own checks: the day, the length, the header's checksum, then the full check) and of the first reserved byte. The other fields only
    /// fail the header check the store shares with the validator, whose sweep covers every bit of them.
    /// </summary>
    internal static IEnumerable<(int Offset, byte Bit)> SampledHeaderFlips()
    {
        yield return (BinaryDayFormat.DateOffset, 0x01);
        yield return (BinaryDayFormat.TransformationCountOffset, 0x01);
        yield return (BinaryDayFormat.ActiveCountOffset, 0x01);
        yield return (BinaryDayFormat.ExemptCountOffset, 0x01);
        yield return (BinaryDayFormat.MaskCountOffset, 0x01);
        yield return (BinaryDayFormat.ChecksumOffset, 0x01);
        yield return (BinaryDayFormat.ReservedOffset, 0x01);
    }

    /// <summary>A flipped header bit as a case, for the store.</summary>
    internal static Corruption Flip(int offset, byte bit)
        => new(FlipName(offset, bit), file => Changed(file, copy => copy[offset] ^= bit), HeaderFlipOutcomes(offset));

    /// <summary>The name of a flipped header bit, for the failure message.</summary>
    internal static string FlipName(int offset, byte bit)
        => "bit 0x" + bit.ToString("x2", CultureInfo.InvariantCulture) + " of header byte " + offset.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The file cut at each section boundary, one byte before and after it, and one byte longer, and cut every 32,771 bytes (a prime, so
    /// the cuts fall at varying positions inside the hashes and index entries). Shorter than the header is an invalid header, the whole
    /// file is valid, any other length doesn't match the counts.
    /// </summary>
    internal static IEnumerable<Corruption> Truncations(SweepDay day)
    {
        var fileLength = day.File.Length;
        var lengths = BoundaryCuts(day.Layout);
        for (var length = 32_771; length < fileLength; length += 32_771)
            lengths.Add(length);

        return lengths.Select(length => Cut(length, fileLength));
    }

    /// <summary>
    /// The lengths the store tells apart: empty, one byte short of the header (both leave nothing to map), the header alone, one byte
    /// short of the file, the whole file and one byte longer. A cut inside a section reaches the same length check as these.
    /// </summary>
    internal static IEnumerable<Corruption> StoreTruncations(SweepDay day)
    {
        var fileLength = day.File.Length;
        return new[] { 0, BinaryDayFormat.HeaderLength - 1, BinaryDayFormat.HeaderLength, fileLength - 1, fileLength, fileLength + 1 }
            .Select(length => Cut(length, fileLength));
    }

    /// <summary>
    /// Header fields changed with the checksum written anew, so the checksum doesn't hide them: each field out of range, and each offset
    /// or length out of step with the counts. They all fail the header check the store shares, so only the validator runs them.
    /// </summary>
    internal static IEnumerable<Corruption> HeaderFieldChanges(SweepDay day)
    {
        var layout = day.Layout;
        yield return Field("magic changed", copy => copy[7] = 0x0B, HeaderInvalid("magic"));
        yield return Field("version 2", copy => SetUInt32(copy, BinaryDayFormat.VersionOffset, 2), HeaderInvalid("version"));
        yield return Field("version 0", copy => SetUInt32(copy, BinaryDayFormat.VersionOffset, 0), HeaderInvalid("version"));
        yield return Field("header length " + Text(BinaryDayFormat.HeaderLength + 1),
            copy => SetUInt32(copy, BinaryDayFormat.HeaderLengthOffset, BinaryDayFormat.HeaderLength + 1), HeaderInvalid("headerLength"));
        yield return Field("date 20261313", copy => SetInt32(copy, BinaryDayFormat.DateOffset, 20261313), HeaderInvalid("date"));
        yield return Field("date 0", copy => SetInt32(copy, BinaryDayFormat.DateOffset, 0), HeaderInvalid("date"));
        var nextDay = DayDate.ToNumber(SampleDay.AddDays(1));
        yield return Field("date " + Text(nextDay), copy => SetInt32(copy, BinaryDayFormat.DateOffset, nextDay), DateMismatch);
        yield return Rounds(FlatFileLimits.MinTransformationCount - 1, HeaderInvalid("transformationCount"));
        yield return Rounds(FlatFileLimits.MaxTransformationCount + 1, HeaderInvalid("transformationCount"));
        yield return Field("active count -1", copy => SetInt64(copy, BinaryDayFormat.ActiveCountOffset, -1), HeaderInvalid("activeCount"));
        yield return Field("active count 2^26 + 1", copy => SetInt64(copy, BinaryDayFormat.ActiveCountOffset, FlatFileLimits.MaxListCount + 1),
            HeaderInvalid("activeCount"));
        yield return Field("active count + 1", copy => SetInt64(copy, BinaryDayFormat.ActiveCountOffset, ActiveCount + 1), HeaderInvalid("offsets"));
        yield return Field("exempt count -1", copy => SetInt64(copy, BinaryDayFormat.ExemptCountOffset, -1), HeaderInvalid("exemptCount"));
        yield return Field("exempt count 2^26 + 1", copy => SetInt64(copy, BinaryDayFormat.ExemptCountOffset, FlatFileLimits.MaxListCount + 1),
            HeaderInvalid("exemptCount"));
        yield return Field("exempt count - 1", copy => SetInt64(copy, BinaryDayFormat.ExemptCountOffset, ExemptCount - 1), HeaderInvalid("offsets"));
        yield return Field("mask count -1", copy => SetInt32(copy, BinaryDayFormat.MaskCountOffset, -1), HeaderInvalid("maskCount"));
        yield return Field("mask count " + Text(FlatFileLimits.MaxMaskCount + 1),
            copy => SetInt32(copy, BinaryDayFormat.MaskCountOffset, FlatFileLimits.MaxMaskCount + 1), HeaderInvalid("maskCount"));
        yield return Field("mask count + 1", copy => SetInt32(copy, BinaryDayFormat.MaskCountOffset, DayMasks.Length + 1), HeaderInvalid("masks"));
        yield return Field("mask count + 158", copy => SetInt32(copy, BinaryDayFormat.MaskCountOffset, DayMasks.Length + 158), HeaderInvalid("offsets"));
        yield return Field("mask length " + Text(BinaryDayFormat.MaskLength + 1),
            copy => SetInt32(copy, BinaryDayFormat.MaskLengthOffset, BinaryDayFormat.MaskLength + 1), HeaderInvalid("maskLength"));
        yield return Field("active list offset + 1", copy => SetInt64(copy, BinaryDayFormat.ActiveListOffsetOffset, BinaryDayFormat.ActiveListOffset + 1),
            HeaderInvalid("offsets"));
        yield return Field("exempt list offset one hash early",
            copy => SetInt64(copy, BinaryDayFormat.ExemptListOffsetOffset, layout.ExemptListOffset - WhiteListFlatFileHash.Size), HeaderInvalid("offsets"));
        yield return Field("active index offset + 1", copy => SetInt64(copy, BinaryDayFormat.ActiveIndexOffsetOffset, layout.ActiveIndexOffset + 1),
            HeaderInvalid("offsets"));
        yield return Field("exempt index offset - 1", copy => SetInt64(copy, BinaryDayFormat.ExemptIndexOffsetOffset, layout.ExemptIndexOffset - 1),
            HeaderInvalid("offsets"));
        yield return Field("masks offset one mask late",
            copy => SetInt64(copy, BinaryDayFormat.MasksOffsetOffset, layout.MasksOffset + BinaryDayFormat.MaskLength), HeaderInvalid("offsets"));
        yield return Field("file length - 1", copy => SetInt64(copy, BinaryDayFormat.FileLengthOffset, layout.FileLength - 1),
            HeaderInvalid("fileLength"));
        yield return Field("table offset one block late",
            copy => SetInt64(copy, BinaryDayFormat.TableOffsetOffset, layout.TableOffset + BinaryDayFormat.BlockSize), HeaderInvalid("offsets"));
        yield return Field("block count + 1", copy => SetInt64(copy, BinaryDayFormat.BlockCountOffset, layout.BlockCount + 1), HeaderInvalid("blockCount"));
        yield return Field("block size " + Text(2 * BinaryDayFormat.BlockSize),
            copy => SetInt32(copy, BinaryDayFormat.BlockSizeOffset, 2 * BinaryDayFormat.BlockSize), HeaderInvalid("blockSize"));
        yield return Field("reserved byte " + Text(BinaryDayFormat.ReservedOffset), copy => copy[BinaryDayFormat.ReservedOffset] = 1,
            HeaderInvalid("reserved"));
        yield return Field("reserved byte 4095", copy => copy[BinaryDayFormat.HeaderLength - 1] = 0x80, HeaderInvalid("reserved"));
    }

    /// <summary>
    /// Header changes that pass the header check, with the checksum written anew: values the format allows (the file stays valid), and
    /// counts with their whole layout (a length that no longer matches).
    /// </summary>
    internal static IEnumerable<Corruption> LayoutChanges()
    {
        yield return Rounds(FlatFileLimits.MinTransformationCount, Valid);
        yield return Rounds(FlatFileLimits.MaxTransformationCount, Valid);

        // The counts with their whole layout, moving the table by at least a block (64 hashes, 158 masks): the file is then too short for
        // them.
        yield return Field("active count + 64 with its layout", copy => Recount(copy, ActiveCount + 64, ExemptCount, DayMasks.Length), CountMismatch);
        yield return Field("exempt count + 64 with its layout", copy => Recount(copy, ActiveCount, ExemptCount + 64, DayMasks.Length), CountMismatch);
        yield return Field("mask count + 158 with its layout", copy => Recount(copy, ActiveCount, ExemptCount, DayMasks.Length + 158), CountMismatch);
    }

    /// <summary>
    /// Counts changed with their whole layout and the checksums written anew, so the file keeps its length with the sections moved: a
    /// deliberate rewrite, which only the validator's whole check finds.
    /// </summary>
    internal static IEnumerable<Corruption> MovedSections(SweepDay day)
    {
        // The same length with the sections moved. Whether the last active hash and the first exempt one, now next to each other in one
        // list, are in order decides which check fails: the list's order, or else its index (the seed fixes which).
        var listsInOrder = day.Exempt[0].AsSpan().SequenceCompareTo(day.Active[day.Active.Length - 1]) > 0;

        // The first exempt hash joins the active list.
        yield return Field("one hash moved to the active list", copy => Recount(copy, ActiveCount + 1, ExemptCount - 1, DayMasks.Length),
            listsInOrder ? HeaderInvalid("activeIndex") : NotSorted(WhiteListFlatFileList.Active));

        // 13 hashes (832 bytes) fewer and 32 masks (832 bytes) more: every later section moves, and the exempt list now starts with the last
        // 13 active hashes. The validator stops at the exempt list or the active index; the store reads the masks first, which now start
        // inside the exempt index.
        yield return new Corruption("13 hashes traded for 32 masks",
            file => Changed(file, copy =>
            {
                Recount(copy, ActiveCount - 13, ExemptCount, DayMasks.Length + 32);
                RewriteChecksum(copy);
            }),
            [listsInOrder ? HeaderInvalid("activeIndex") : NotSorted(WhiteListFlatFileList.Exempt)]);
    }

    /// <summary>
    /// One byte changed without new checksums in a block the lookups read (the lone hash's index slot and the hash itself, in each list),
    /// and in the masks, which the store reads when it opens the day: the validator finds every one, and the store fails the lookups that
    /// read the block, answers the others, and fails the opening for the masks.
    /// </summary>
    internal static IEnumerable<Corruption> BlockDamages(SweepDay day)
    {
        foreach (var list in new[] { WhiteListFlatFileList.Active, WhiteListFlatFileList.Exempt })
        {
            var hashes = list == WhiteListFlatFileList.Active ? day.Active : day.Exempt;
            var listOffset = (int)(list == WhiteListFlatFileList.Active ? BinaryDayFormat.ActiveListOffset : day.Layout.ExemptListOffset);
            var indexOffset = (int)(list == WhiteListFlatFileList.Active ? day.Layout.ActiveIndexOffset : day.Layout.ExemptIndexOffset);
            var name = list == WhiteListFlatFileList.Active ? "active" : "exempt";
            var position = LoneHash(hashes);
            var slot = indexOffset + (Prefix(hashes[position]) * sizeof(uint));
            var hash = listOffset + (position * WhiteListFlatFileHash.Size) + 40;
            yield return new Corruption(name + " index slot changed, checksums kept", file => Changed(file, copy => copy[slot] ^= 0x01),
                [BlockDamaged], [BlockDamaged, Valid]);
            yield return new Corruption(name + " hash changed, checksums kept", file => Changed(file, copy => copy[hash] ^= 0x01),
                [BlockDamaged], [BlockDamaged, Valid]);
        }

        var masks = (int)day.Layout.MasksOffset;
        yield return new Corruption("mask character Z, checksums kept", file => Changed(file, copy => copy[masks + 30] = (byte)'Z'), [BlockDamaged]);
    }

    /// <summary>
    /// Changes behind the header with the checksums written anew: index entries moved inside their list (a lookup without the full check
    /// would miss a hash) or swapped (a bucket ending before it starts), hashes swapped, masks changed.
    /// </summary>
    internal static IEnumerable<Corruption> BodyChanges(SweepDay day)
    {
        foreach (var list in new[] { WhiteListFlatFileList.Active, WhiteListFlatFileList.Exempt })
        {
            var hashes = list == WhiteListFlatFileList.Active ? day.Active : day.Exempt;
            var listOffset = (int)(list == WhiteListFlatFileList.Active ? BinaryDayFormat.ActiveListOffset : day.Layout.ExemptListOffset);
            var indexOffset = (int)(list == WhiteListFlatFileList.Active ? day.Layout.ActiveIndexOffset : day.Layout.ExemptIndexOffset);
            var field = list == WhiteListFlatFileList.Active ? "activeIndex" : "exemptIndex";
            var position = LoneHash(hashes);
            var slot = indexOffset + (Prefix(hashes[position]) * sizeof(uint));
            var name = list == WhiteListFlatFileList.Active ? "active" : "exempt";

            // The hash's slot holds its position, the next slot the position after it: both in place, each still between its neighbours.
            yield return Field(name + " index slot moved up", copy => SetUInt32(copy, slot, (uint)position + 1), HeaderInvalid(field));
            yield return Field(name + " index next slot moved down", copy => SetUInt32(copy, slot + sizeof(uint), (uint)position),
                HeaderInvalid(field));
            yield return Field(name + " index slots swapped", copy =>
            {
                SetUInt32(copy, slot, (uint)position + 1);
                SetUInt32(copy, slot + sizeof(uint), (uint)position);
            }, HeaderInvalid(field));
            yield return Field(name + " hashes swapped", copy => Swap(copy, listOffset + ((position - 1) * WhiteListFlatFileHash.Size),
                listOffset + (position * WhiteListFlatFileHash.Size)), NotSorted(list));
        }

        var masks = (int)day.Layout.MasksOffset;
        yield return Field("mask character Z", copy => copy[masks + 30] = (byte)'Z', HeaderInvalid("masks"));
    }

    /// <summary>
    /// Writes the block table and the header's checksum anew, as the writer does, independently of the library: an XXH3-64 of each 4 KiB
    /// block before the table, then the XXH128 of the header's first <see cref="BinaryDayFormat.ChecksumOffset"/> bytes and the table.
    /// Where the header's table offset or block count don't fit the file, the table is left and the checksum covers what the file holds.
    /// </summary>
    internal static void RewriteChecksum(byte[] file)
    {
        var tableOffset = BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(BinaryDayFormat.TableOffsetOffset));
        var blocks = BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(BinaryDayFormat.BlockCountOffset));
        var fits = tableOffset == BinaryDayFormat.HeaderLength + (blocks * 4096) && tableOffset + (blocks * 8) <= file.Length;
        if (fits)
        {
            for (var block = 0; block < blocks; block++)
            {
                var hash = XxHash3.HashToUInt64(file.AsSpan(BinaryDayFormat.HeaderLength + (block * 4096), 4096));
                BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan((int)tableOffset + (block * 8)), hash);
            }
        }

        var start = (int)Math.Min(Math.Max(tableOffset, BinaryDayFormat.HeaderLength), file.Length);
        var length = fits ? (int)(blocks * 8) : 0;
        HeaderChecksum(file, file.AsSpan(start, length)).CopyTo(file, BinaryDayFormat.ChecksumOffset);
    }

    /// <summary>The XXH128 of the header's first <see cref="BinaryDayFormat.ChecksumOffset"/> bytes, then <paramref name="table"/>.</summary>
    internal static byte[] HeaderChecksum(byte[] file, ReadOnlySpan<byte> table)
    {
        var hash = new XxHash128();
        hash.Append(file.AsSpan(0, BinaryDayFormat.ChecksumOffset));
        hash.Append(table);
        return hash.GetHashAndReset();
    }

    /// <summary>The XXH128 the header should hold for the table the file holds now (the table isn't written anew).</summary>
    internal static byte[] HeaderChecksumOfTheTable(byte[] file)
    {
        var tableOffset = (int)BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(BinaryDayFormat.TableOffsetOffset));
        return HeaderChecksum(file, file.AsSpan(tableOffset));
    }

    /// <summary>The offset of the 4 KiB block that holds the byte at <paramref name="offset"/>.</summary>
    internal static long BlockOf(long offset) => BinaryDayFormat.HeaderLength + ((offset - BinaryDayFormat.HeaderLength) / 4096 * 4096);

    // The file cut to (or extended to) a length, and the outcome of that length.
    private static Corruption Cut(int length, int fileLength)
    {
        var outcome = length < BinaryDayFormat.HeaderLength ? HeaderInvalid("headerLength") : length == fileLength ? Valid : CountMismatch;
        return new Corruption((length > fileLength ? "extended to " : "cut to ") + Text(length), file => Resized(file, length), [outcome]);
    }

    // Each section boundary, one byte before and one after it.
    private static SortedSet<int> BoundaryCuts(BinaryDayLayout layout)
    {
        var lengths = new SortedSet<int>();
        foreach (var boundary in new[] { 0L, BinaryDayFormat.HeaderLength, layout.ExemptListOffset, layout.ActiveIndexOffset, layout.ExemptIndexOffset,
            layout.MasksOffset, layout.MasksEnd, layout.TableOffset, layout.FileLength })
        {
            lengths.Add((int)boundary);
            lengths.Add((int)boundary + 1);
            if (boundary != 0)
                lengths.Add((int)boundary - 1);
        }

        return lengths;
    }

    private static IEnumerable<int> ReservedSample()
    {
        yield return BinaryDayFormat.ReservedOffset;
        for (var offset = BinaryDayFormat.ReservedOffset + 1; offset < BinaryDayFormat.HeaderLength - 1; offset += 61)
            yield return offset;
        yield return BinaryDayFormat.HeaderLength - 1;
    }

    // A header change with the checksum written anew.
    private static Corruption Field(string name, Action<byte[]> change, params string[] outcomes)
        => new(name, file => Changed(file, copy =>
        {
            change(copy);
            RewriteChecksum(copy);
        }), outcomes);

    private static byte[] Changed(byte[] file, Action<byte[]> change)
    {
        var copy = (byte[])file.Clone();
        change(copy);
        return copy;
    }

    private static byte[] Resized(byte[] file, int length)
    {
        var copy = new byte[length];
        Array.Copy(file, copy, Math.Min(length, file.Length));
        return copy;
    }

    // Every field but the checksum from these counts, as the writer would write them.
    private static void Recount(byte[] file, long active, long exempt, int masks)
    {
        BinaryDayHeader.TryRead(file.AsSpan(0, BinaryDayFormat.HeaderLength), out var read).ShouldBeNull();
        file.AsSpan(0, BinaryDayFormat.ChecksumOffset).Clear();
        new BinaryDayHeader(read.Date, read.TransformationCount, active, exempt, masks).Write(file);
    }

    // The position of a hash after the first that is alone in its bucket, so its slot and the next one hold its position and the one after.
    private static int LoneHash(byte[][] hashes)
    {
        for (var position = 1; position < hashes.Length - 1; position++)
        {
            if (Prefix(hashes[position - 1]) < Prefix(hashes[position]) && Prefix(hashes[position]) < Prefix(hashes[position + 1]))
                return position;
        }

        throw new InvalidOperationException("The day has no hash alone in its bucket: choose another seed.");
    }

    /// <summary>The 16-bit prefix of a hash (its first two bytes, big-endian): its slot in a list's index.</summary>
    internal static int Prefix(byte[] hash) => (hash[0] << 8) | hash[1];

    /// <summary>Swaps the 64-byte hashes at <paramref name="first"/> and <paramref name="second"/>.</summary>
    internal static void Swap(byte[] file, int first, int second)
    {
        var copy = file.AsSpan(first, WhiteListFlatFileHash.Size).ToArray();
        file.AsSpan(second, WhiteListFlatFileHash.Size).CopyTo(file.AsSpan(first, WhiteListFlatFileHash.Size));
        copy.CopyTo(file.AsSpan(second, WhiteListFlatFileHash.Size));
    }

    internal static void SetInt32(byte[] file, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(offset), value);

    internal static void SetUInt32(byte[] file, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);

    internal static void SetInt64(byte[] file, int offset, long value) => BinaryPrimitives.WriteInt64LittleEndian(file.AsSpan(offset), value);

    private static Corruption Rounds(int rounds, string outcome)
        => Field("rounds " + Text(rounds), copy => SetInt32(copy, BinaryDayFormat.TransformationCountOffset, rounds), outcome);

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A damaged copy of the sweep's day: its name, how it is made from the valid file and the outcomes it may have.</summary>
/// <param name="Name">What changed, for the failure message.</param>
/// <param name="Damage">Makes the damaged copy from the valid file (which it leaves as it is).</param>
/// <param name="Outcomes">The outcomes the validator may return (<see cref="DayCorruptions.Outcome{T}"/>).</param>
/// <param name="StoreOutcomes">The outcomes the store may return, when they differ: it checks a block only when a lookup reads it, so a
/// lookup that reads only intact blocks gets the reference answer.</param>
internal sealed record Corruption(string Name, Func<byte[], byte[]> Damage, string[] Outcomes, string[]? StoreOutcomes = null)
{
    internal string[] ForStore => StoreOutcomes ?? Outcomes;
}

/// <summary>The sweep's valid day: its file, its lists, hashes it doesn't hold and its layout.</summary>
internal sealed class SweepDay(byte[] file, byte[][] active, byte[][] exempt, byte[][] absent, BinaryDayLayout layout)
{
    internal byte[] File { get; } = file;

    internal byte[][] Active { get; } = active;

    internal byte[][] Exempt { get; } = exempt;

    internal BinaryDayLayout Layout { get; } = layout;

    /// <summary>
    /// The store's probes and their reference answers, from the lists alone: each hash of both lists, hashes of neither (also in the first
    /// and the last index slot), and lists of several candidates (the first one either list holds wins, the active list first).
    /// </summary>
    internal IEnumerable<(WhiteListFlatFileHash[] Candidates, WhiteListFlatFileMatch Expected)> Probes()
    {
        foreach (var hash in Active)
            yield return ([StoreDays.Hash(hash)], WhiteListFlatFileMatch.Active(0));
        foreach (var hash in Exempt)
            yield return ([StoreDays.Hash(hash)], WhiteListFlatFileMatch.Exempt(0));

        var missing = absent.Append(HashOf()).Append(HashOf((0, 0xFF), (1, 0xFF), (63, 0xFF))).ToArray();
        foreach (var hash in missing)
            yield return ([StoreDays.Hash(hash)], WhiteListFlatFileMatch.None);

        yield return ([StoreDays.Hash(missing[0]), StoreDays.Hash(Exempt[3]), StoreDays.Hash(Active[5])], WhiteListFlatFileMatch.Exempt(1));
        yield return ([StoreDays.Hash(missing[1]), StoreDays.Hash(missing[2]), StoreDays.Hash(Active[7])], WhiteListFlatFileMatch.Active(2));
        yield return ([StoreDays.Hash(Active[9]), StoreDays.Hash(Exempt[0])], WhiteListFlatFileMatch.Active(0));
    }
}
