using System.Buffers.Binary;
using System.Collections.Concurrent;

using Bogus;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;

using Shouldly;

using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

public sealed partial class BinaryDayValidatorTest
{
    // FileAsync's files by their JSON: each is decoded once per test run and copied for each test, since most tests start from one of
    // a few files and a mutation run repeats them for each mutant (#553).
    private static readonly ConcurrentDictionary<string, byte[]> Files = new(StringComparer.Ordinal);

    // A valid file of the given lists and masks, as bytes: a copy the caller may change.
    internal static async Task<byte[]> FileAsync(byte[][] active, byte[][] exempt, params string[] masks)
    {
        var json = MinistryJson(active, exempt, masks: Masks(masks));
        if (!Files.TryGetValue(json, out var file))
        {
            using var directory = new TempDirectory();
            var path = directory.File("day.bin");
            await DecodeAsync(json, path);
            file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            Files.TryAdd(json, file);
        }

        return (byte[])file.Clone();
    }

    internal static async Task<byte[]> FileAsync(Faker faker, int active = 5, int exempt = 3)
        => await FileAsync(SortedHashes(faker, active), SortedHashes(faker, exempt), Mask, "XX10202525YYYYYYYYYYYYYYYY");

    // Both paths (one thread, and the structural checks on a second thread) check the file, and they must report the same: every test
    // that goes through here asserts it too. Returns the second thread's result.
    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(byte[] file, DateOnly? expected = null)
    {
        var oneThread = await ValidateAsync(file, secondThread: false, expected);
        var twoThreads = await ValidateAsync(file, secondThread: true, expected);
        ShouldBeTheSame(twoThreads, oneThread);
        return twoThreads;
    }

    private static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(byte[] file, bool secondThread, DateOnly? expected = null)
    {
        using var stream = new MemoryStream(file);
        return await BinaryDayValidator.ValidateAsync(stream, expected ?? SampleDay, secondThread, TestContext.Current.CancellationToken);
    }

    internal static void ShouldBeTheSame(OpenUrzednikResult<BinaryDayInfo> actual, OpenUrzednikResult<BinaryDayInfo> expected)
    {
        actual.IsSuccess.ShouldBe(expected.IsSuccess);
        if (expected.IsSuccess)
        {
            actual.Value.Date.ShouldBe(expected.Value.Date);
            actual.Value.TransformationCount.ShouldBe(expected.Value.TransformationCount);
            actual.Value.ActiveCount.ShouldBe(expected.Value.ActiveCount);
            actual.Value.ExemptCount.ShouldBe(expected.Value.ExemptCount);
            actual.Value.Masks.ShouldBe(expected.Value.Masks);
            return;
        }

        actual.Errors.Count.ShouldBe(expected.Errors.Count);
        for (var i = 0; i < expected.Errors.Count; i++)
        {
            actual.Errors[i].GetType().ShouldBe(expected.Errors[i].GetType());
            actual.Errors[i].Message.ShouldBe(expected.Errors[i].Message);
            actual.Errors[i].Metadata.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")
                .ShouldBe(expected.Errors[i].Metadata.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}"));
        }
    }

    internal static long ReadInt64(byte[] file, int offset) => BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(offset));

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
