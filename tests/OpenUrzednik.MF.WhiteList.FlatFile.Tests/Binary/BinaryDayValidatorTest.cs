using System.Buffers.Binary;
using System.Security.Cryptography;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayValidatorTest
{
    // A valid file of the given lists and masks, as bytes.
    private static async Task<byte[]> FileAsync(byte[][] active, byte[][] exempt, params string[] masks)
    {
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        await DecodeAsync(MinistryJson(active, exempt, masks: Masks(masks)), path);
        return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
    }

    private static async Task<byte[]> FileAsync(Faker faker, int active = 5, int exempt = 3)
        => await FileAsync(SortedHashes(faker, active), SortedHashes(faker, exempt), Mask, "XX10202525YYYYYYYYYYYYYYYY");

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(byte[] file, DateOnly? expected = null)
    {
        using var stream = new MemoryStream(file);
        return await BinaryDayValidator.ValidateAsync(stream, expected ?? SampleDay, TestContext.Current.CancellationToken);
    }

    // A file changed after it was written gets a new SHA-256, so the check after the checksum sees the change.
    private static void RewriteChecksum(byte[] file)
    {
        var data = new byte[file.Length - BinaryDayFormat.HeaderLength + BinaryDayFormat.ChecksumOffset];
        Array.Copy(file, BinaryDayFormat.HeaderLength, data, 0, file.Length - BinaryDayFormat.HeaderLength);
        Array.Copy(file, 0, data, file.Length - BinaryDayFormat.HeaderLength, BinaryDayFormat.ChecksumOffset);
        SHA256.HashData(data).CopyTo(file, BinaryDayFormat.ChecksumOffset);
    }

    private static long ReadInt64(byte[] file, int offset) => BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(offset));

    // The corruption sweep (DayCorruptions): each case's outcome, or a description of it when it isn't one the case allows. A valid
    // outcome must also be the day the file holds.
    private static async Task<List<string>> SweepAsync(SweepDay day, IEnumerable<Corruption> corruptions)
    {
        var mismatches = new List<string>();
        foreach (var corruption in corruptions)
        {
            var file = corruption.Damage(day.File);
            var result = default(OpenUrzednikResult<BinaryDayInfo>);
            await Should.NotThrowAsync(async () => result = await ValidateAsync(file), corruption.Name);
            var outcome = DayCorruptions.Outcome(result);
            if (!corruption.Outcomes.Contains(outcome))
                mismatches.Add(corruption.Name + ": " + outcome);
            else if (result.IsSuccess && !IsTheDay(result.Value, file))
                mismatches.Add(corruption.Name + ": another day");
        }

        return mismatches;
    }

    // The sweep day's info, with the rounds its header holds.
    private static bool IsTheDay(BinaryDayInfo info, byte[] file)
    {
        var counts = info.ActiveCount == DayCorruptions.ActiveCount && info.ExemptCount == DayCorruptions.ExemptCount;
        return counts && info.Date.DayNumber == SampleDay.DayNumber
            && info.TransformationCount == BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(BinaryDayFormat.TransformationCountOffset))
            && info.Masks.SequenceEqual(DayCorruptions.DayMasks);
    }
}
