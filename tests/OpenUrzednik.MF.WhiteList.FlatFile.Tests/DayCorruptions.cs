using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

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
/// The day is about 530 KB (the header, two indexes of 256 KiB, the lists), so a case that gets past the header costs a SHA-256 of the
/// whole file, and a store case also a file written and mapped. The cases are therefore chosen, not exhaustive over the file: every bit
/// of the header's fields, a sample of the checksum and the reserved bytes, each section boundary, a stride of truncations, and the
/// header, index, list and mask changes that reach each check. The mutation shards re-run these tests for every mutant they cover
/// (ADR-0028), so the store runs a smaller set: the header bits whose case gets past the header check it shares with the validator
/// (<see cref="SampledHeaderFlips"/>), the cuts to the lengths it tells apart (<see cref="StoreTruncations"/>), and of the header changes
/// only those that pass that check (<see cref="LayoutChanges"/>).
/// </remarks>
internal static class DayCorruptions
{
    internal const int ActiveCount = 50;
    internal const int ExemptCount = 20;

    /// <summary>The outcome of a valid file: the validator returns the day, the store the reference answer for every probe.</summary>
    internal const string Valid = "valid";

    internal const string ChecksumMismatch = "checksum mismatch";
    internal const string DateMismatch = "date mismatch";
    internal const string CountMismatch = "count mismatch";

    /// <summary>The days' masks: one of each kind of character.</summary>
    internal static readonly string[] DayMasks = [Mask, "XX10202525YYYYYYYYYYYYYYYY", "XX12345678901234567890YYYY"];

    // The header's fields as (name, offset, length, the outcome of the field's own check, the outcome of a value that stays in range):
    // a value the field's check accepts is seen by the first later check (another day, offsets or a length that no longer follow from the
    // counts, the checksum).
    private static readonly (string Name, int Offset, int Length, string Invalid, string? InRange)[] Fields =
    [
        ("magic", 0, 8, HeaderInvalid("magic"), null),
        ("version", BinaryDayFormat.VersionOffset, 4, HeaderInvalid("version"), null),
        ("headerLength", BinaryDayFormat.HeaderLengthOffset, 4, HeaderInvalid("headerLength"), null),
        ("date", BinaryDayFormat.DateOffset, 4, HeaderInvalid("date"), DateMismatch),
        ("transformationCount", BinaryDayFormat.TransformationCountOffset, 4, HeaderInvalid("transformationCount"), ChecksumMismatch),
        ("activeCount", BinaryDayFormat.ActiveCountOffset, 8, HeaderInvalid("activeCount"), HeaderInvalid("offsets")),
        ("exemptCount", BinaryDayFormat.ExemptCountOffset, 8, HeaderInvalid("exemptCount"), HeaderInvalid("offsets")),
        ("maskCount", BinaryDayFormat.MaskCountOffset, 4, HeaderInvalid("maskCount"), HeaderInvalid("fileLength")),
        ("maskLength", BinaryDayFormat.MaskLengthOffset, 4, HeaderInvalid("maskLength"), null),
        ("activeListOffset", BinaryDayFormat.ActiveListOffsetOffset, 8, HeaderInvalid("offsets"), null),
        ("exemptListOffset", BinaryDayFormat.ExemptListOffsetOffset, 8, HeaderInvalid("offsets"), null),
        ("activeIndexOffset", BinaryDayFormat.ActiveIndexOffsetOffset, 8, HeaderInvalid("offsets"), null),
        ("exemptIndexOffset", BinaryDayFormat.ExemptIndexOffsetOffset, 8, HeaderInvalid("offsets"), null),
        ("masksOffset", BinaryDayFormat.MasksOffsetOffset, 8, HeaderInvalid("offsets"), null),
        ("fileLength", BinaryDayFormat.FileLengthOffset, 8, HeaderInvalid("fileLength"), null),
        ("checksum", BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength, ChecksumMismatch, null),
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
                return inRange is null ? [invalid] : [invalid, inRange];
        }

        return [HeaderInvalid("reserved")];
    }

    /// <summary>
    /// The header bits the validator sweeps: every bit of the fields before the checksum; the first and the last checksum byte and two
    /// between them (the 32 bytes are compared as a whole, and each case costs a full read of the file); and the reserved bytes 128, 129,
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
        yield return (BinaryDayFormat.ChecksumOffset + 10, 0x08);
        yield return (BinaryDayFormat.ChecksumOffset + 21, 0x20);
        yield return (BinaryDayFormat.ReservedOffset - 1, 0x80);

        foreach (var offset in ReservedSample())
            yield return (offset, (byte)(1 << (offset % 8)));
    }

    /// <summary>
    /// The header bits the store sweeps: the lowest bit of the date, the rounds, each count and the checksum (the value stays in range
    /// and reaches the store's own checks: the day, the length, the full check) and of the first reserved byte. The other fields only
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
        yield return Field("mask count + 1", copy => SetInt32(copy, BinaryDayFormat.MaskCountOffset, DayMasks.Length + 1), HeaderInvalid("fileLength"));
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
        yield return Field("reserved byte 128", copy => copy[BinaryDayFormat.ReservedOffset] = 1, HeaderInvalid("reserved"));
        yield return Field("reserved byte 4095", copy => copy[BinaryDayFormat.HeaderLength - 1] = 0x80, HeaderInvalid("reserved"));
    }

    /// <summary>
    /// Header changes that pass the header check, with the checksum written anew: values the format allows (the file stays valid), and
    /// counts with their whole layout (a length that no longer matches, or the same length with the sections moved).
    /// </summary>
    internal static IEnumerable<Corruption> LayoutChanges(SweepDay day)
    {
        yield return Rounds(FlatFileLimits.MinTransformationCount, Valid);
        yield return Rounds(FlatFileLimits.MaxTransformationCount, Valid);

        // The counts with their whole layout: the file is then too short or too long for them.
        yield return Field("active count + 1 with its layout", copy => Recount(copy, ActiveCount + 1, ExemptCount, DayMasks.Length), CountMismatch);
        yield return Field("exempt count - 1 with its layout", copy => Recount(copy, ActiveCount, ExemptCount - 1, DayMasks.Length), CountMismatch);
        yield return Field("mask count - 1 with its layout", copy => Recount(copy, ActiveCount, ExemptCount, DayMasks.Length - 1), CountMismatch);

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
            [listsInOrder ? HeaderInvalid("activeIndex") : NotSorted(WhiteListFlatFileList.Exempt)], [HeaderInvalid("masks")]);
    }

    /// <summary>
    /// Changes behind the header: index entries moved inside their list (a lookup without the full check would miss a hash) or swapped
    /// (a bucket ending before it starts), hashes swapped, masks changed; with the checksum written anew, and a mask without it.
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

        // Without a new checksum the validator stops at the checksum; the store reads the masks when it maps the file, before its check.
        yield return new Corruption("mask character Z, checksum kept", file => Changed(file, copy => copy[masks + 30] = (byte)'Z'),
            [ChecksumMismatch], [HeaderInvalid("masks")]);
    }

    /// <summary>Writes the header's SHA-256 anew (bytes [4096, end), then [0, 96)), as the writer does.</summary>
    internal static void RewriteChecksum(byte[] file)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(file, BinaryDayFormat.HeaderLength, file.Length - BinaryDayFormat.HeaderLength);
        sha.AppendData(file, 0, BinaryDayFormat.ChecksumOffset);
        sha.GetHashAndReset().CopyTo(file, BinaryDayFormat.ChecksumOffset);
    }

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
            layout.MasksOffset, layout.FileLength })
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
/// <param name="StoreOutcomes">The outcomes the store may return, when they differ: it checks the masks when it maps the file, before
/// the full check.</param>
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
