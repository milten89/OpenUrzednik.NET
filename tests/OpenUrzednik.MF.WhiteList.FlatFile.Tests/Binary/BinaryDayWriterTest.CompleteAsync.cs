using System.Buffers.Binary;
using System.Globalization;

using Bogus;

using FsCheck;
using FsCheck.Fluent;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// The round trip of the binary day file (#500): a day the writer completes validates, and both hot-store lookups (the memory store's
// arrays, the disk store's mapped file) answer every probe as a HashSet of each list does. The archive path (JsonDayDecoder, then
// CompleteAsync) never validates what it wrote, so these tests guard the writer's output. Random days run as an FsCheck property; the
// edge days random generation rarely reaches are fixed tests.
public partial class BinaryDayWriterTest
{
    // CI runs the property with a fixed seed and FixedCases cases, so every run checks the same days (testing.md). The weekly job
    // (mutation.yml) sets CasesVariable: that many cases from a random seed. ReplayVariable replays a failure: the "seed,gamma,size" of
    // FsCheck's "Replay directly at failing step" line (a seed and gamma alone don't: each case's size depends on the case count).
    private const string CasesVariable = "OPEN_URZEDNIK_PROPERTY_CASES";
    private const string ReplayVariable = "OPEN_URZEDNIK_PROPERTY_REPLAY";
    private const int FixedCases = 30;
    private const ulong FixedSeed = 500;
    private const ulong FixedGamma = 0x9E3779B97F4A7C15;

    // Stryker.NET's Microsoft Testing Platform runner sets this variable for every test host it starts (5.2.0,
    // Stryker.TestRunner.MicrosoftTestPlatform/MicrosoftTestingPlatformRunner.cs, BuildEnvironmentVariables). The mutation shards rerun
    // each test that covers a mutant for that mutant (ADR-0028), so the property stays out of them: the fixed tests kill the mutants.
    private const string StrykerMutantFileVariable = "STRYKER_MUTANT_FILE";

    private const int Rounds = 5000;

    private const string EmptyLists = "empty lists";
    private const string OneCrowdedPrefix = "one crowded prefix";
    private const string FirstAndLastPrefix = "first and last prefix";
    private const string HashInBothLists = "hash in both lists";

    [Fact]
    public async Task CompleteAsync_ExemptWrittenFirst_CopiesItAfterTheActiveListAndDeletesTheSideFile()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, 3);
        var exempt = SortedHashes(faker, 2);
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");

        // Act
        using (var writer = new BinaryDayWriter(path, static stream => stream))
        {
            writer.BeginExempt();
            await writer.WriteAsync(exempt.SelectMany(h => h).ToArray(), 0, 128, TestContext.Current.CancellationToken);
            writer.BeginActive();
            await writer.WriteAsync(active.SelectMany(h => h).ToArray(), 0, 192, TestContext.Current.CancellationToken);
            await writer.CompleteAsync(SampleDay, 7, [Mask], TestContext.Current.CancellationToken);
        }

        // Assert
        directory.Files().ShouldBe([path]);
        var file = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        file.AsSpan(4096, 192).ToArray().ShouldBe(active.SelectMany(h => h).ToArray());
        file.AsSpan(4096 + 192, 128).ToArray().ShouldBe(exempt.SelectMany(h => h).ToArray());
        using var stream = new MemoryStream(file);
        var validated = await BinaryDayValidator.ValidateAsync(stream, SampleDay, TestContext.Current.CancellationToken);
        validated.IsSuccess.ShouldBeTrue();
        validated.Value.TransformationCount.ShouldBe(7);
    }

    [Fact]
    public async Task CompleteAsync_Completed_FlushesTheWholeFileToTheDiskAfterTheHeader()
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        var hashes = SortedHashes(faker, 2).SelectMany(h => h).ToArray();
        using var directory = new TempDirectory();
        var path = directory.File("day.bin");
        var created = new List<FlushRecordingFileStream>();
        using var writer = new BinaryDayWriter(path, static stream => stream, newPath =>
        {
            var file = new FlushRecordingFileStream(newPath, FileMode.CreateNew, options: FileOptions.Asynchronous);
            created.Add(file);
            return file;
        });
        writer.BeginActive();
        await writer.WriteAsync(hashes, 0, hashes.Length, TestContext.Current.CancellationToken);
        writer.BeginExempt();

        // Act
        await writer.CompleteAsync(SampleDay, 1, [Mask], TestContext.Current.CancellationToken);

        // Assert: one flush to the disk, after the header (written last, at the start) and with the whole file written.
        var length = new BinaryDayLayout(2, 0, 1).FileLength;
        created.ShouldHaveSingleItem().Flushes.ShouldBe([(true, BinaryDayFormat.HeaderLength, length)]);
    }

    [Fact]
    public async Task CompleteAsync_RandomListsInEitherOrder_ValidatesAndBothLookupsMatchTheReference()
    {
        // Arrange
        Assert.SkipWhen(Environment.GetEnvironmentVariable(StrykerMutantFileVariable) is not null,
            "Under Stryker.NET: the fixed tests kill the mutants, the property would only rerun for each of them.");
        var config = PropertyConfig();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = new TempDirectory();
        var file = 0;
        var days = ArbMap.Default.ArbFor<(DoNotSize<ulong>[] Active, DoNotSize<ulong>[] Exempt, byte[] Masks, DoNotSize<ulong>[] Absent, bool ExemptFirst)>();
        var property = Prop.ForAll(days, async day => await RoundTripAsync(
            directory.File(Invariant($"day-{++file}.bin")),
            new DaySet(Hashes(day.Active), Hashes(day.Exempt), day.Masks.Select(value => MaskOf(value)).ToArray(), day.ExemptFirst),
            day.Absent.Select(value => HashFrom(value.Item)),
            cancellationToken));

        // Act & Assert: FsCheck blocks on each case's task, so it runs off the test's synchronization context; the first failing case
        // throws, shrunk, with its seed.
        await Task.Run(() => property.Check(config), cancellationToken);
    }

    [Theory]
    [InlineData(EmptyLists)]
    [InlineData(OneCrowdedPrefix)]
    [InlineData(FirstAndLastPrefix)]
    [InlineData(HashInBothLists)]
    public async Task CompleteAsync_EdgeLists_ValidatesAndBothLookupsMatchTheReference(string set)
    {
        // Arrange
        var faker = new Faker().WithConstantSeed();
        using var directory = new TempDirectory();
        var day = EdgeSet(set, faker);

        // Act & Assert
        await RoundTripAsync(directory.File("day.bin"), day, [], TestContext.Current.CancellationToken);
    }

    // The days random generation rarely reaches, each in the list order that adds most: an empty side file, one bucket of 300 hashes whose
    // neighbours are in the other list, the first and the last index slot with the lowest and the highest hash, a hash in both lists
    // (the active list wins). A day of the most masks is ValidateAsync_MostMasksTheLimitsAllow_ReturnsTheDay's.
    private static DaySet EdgeSet(string set, Faker faker)
    {
        switch (set)
        {
            case EmptyLists:
                return new DaySet([], [], [], ExemptFirst: true);
            case OneCrowdedPrefix:
                var crowded = Enumerable.Range(1, 300).Select(i => HashOf((0, 0x12), (1, 0x34), (62, (byte)(i >> 8)), (63, (byte)i))).ToArray();
                return new DaySet(crowded.Where((_, i) => i % 2 == 0).ToArray(), crowded.Where((_, i) => i % 2 == 1).ToArray(), [Mask],
                    ExemptFirst: false);
            case FirstAndLastPrefix:
                return new DaySet(
                    [HashOf(), HashOf((63, 1)), HashOf((0, 0xFF), (1, 0xFF), (63, 0x10)), Highest()],
                    [HashOf((2, 1)), HashOf((0, 0xFF), (1, 0xFF))],
                    [Mask],
                    ExemptFirst: true);
            case HashInBothLists:
                var active = SortedHashes(faker, 20);
                var exempt = StoreDays.Sorted(active.Skip(5).Take(5).Concat(SortedHashes(faker, 5)).ToArray());
                return new DaySet(active, exempt, [Mask], ExemptFirst: true);
            default:
                throw new ArgumentOutOfRangeException(nameof(set), set, "No such edge set.");
        }
    }

    // Writes the day, validates it, and asks both lookups every probe: each hash of both lists, its neighbours one below and one above
    // (as 512-bit numbers, so they sort right next to it), the absent hashes, and the lowest and the highest hash; one at a time, then all
    // of them in one call, where the first candidate either list holds wins. The day's file is deleted after it, so the weekly run's 1,000
    // days (about 0.5 GB) don't pile up.
    private static async Task RoundTripAsync(string path, DaySet set, IEnumerable<byte[]> absent, CancellationToken cancellationToken)
    {
        var written = await WriteDayAsync(path, set, cancellationToken);
        written.ActiveCount.ShouldBe(set.Active.Length);
        written.ExemptCount.ShouldBe(set.Exempt.Length);

        BinaryDayInfo info;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read))
        {
            var validated = await BinaryDayValidator.ValidateAsync(stream, SampleDay, cancellationToken);
            validated.IsSuccess.ShouldBeTrue(validated.IsSuccess ? "" : validated.Errors[0].Message);
            info = validated.Value;
        }

        info.ActiveCount.ShouldBe(set.Active.Length);
        info.ExemptCount.ShouldBe(set.Exempt.Length);
        info.TransformationCount.ShouldBe(Rounds);
        info.Masks.ShouldBe(set.Masks);

        using (var day = new WhiteListFlatFileDay(path, info))
            await LookUpAsync(path, day, set, absent, cancellationToken);

        // Disposing the day deletes its file, unless the system refuses; the store's clean-up isn't here to catch that.
        File.Delete(path);
    }

    private static async Task LookUpAsync(string path, WhiteListFlatFileDay day, DaySet set, IEnumerable<byte[]> absent,
        CancellationToken cancellationToken)
    {
        using var memory = await ArrayDayLookup.ReadAsync(day, cancellationToken);
        var opened = MappedDayLookup.Open(path, SampleDay);
        opened.IsSuccess.ShouldBeTrue(opened.IsSuccess ? "" : opened.Errors[0].Message);
        using var mapped = opened.Value;
        mapped.Info.Masks.ShouldBe(set.Masks);

        var active = new HashSet<WhiteListFlatFileHash>(set.Active.Select(StoreDays.Hash));
        var exempt = new HashSet<WhiteListFlatFileHash>(set.Exempt.Select(StoreDays.Hash));
        var probes = set.Active.Concat(set.Exempt)
            .SelectMany(hash => new[] { hash, Neighbour(hash, -1), Neighbour(hash, 1) })
            .Concat(absent)
            .Append(HashOf())
            .Append(Highest())
            .Select(StoreDays.Hash)
            .ToArray();
        var mismatches = new List<string>();
        foreach (var (name, lookup) in new (string, DayLookup)[] { ("memory", memory), ("mapped", mapped) })
        {
            foreach (var probe in probes)
                Compare(name, lookup, [probe], active, exempt, mismatches);
            Compare(name, lookup, probes, active, exempt, mismatches);
        }

        mismatches.ShouldBeEmpty();
    }

    private static async Task<BinaryDayInfo> WriteDayAsync(string path, DaySet set, CancellationToken cancellationToken)
    {
        using var writer = new BinaryDayWriter(path, static stream => stream);
        if (set.ExemptFirst)
        {
            writer.BeginExempt();
            await WriteListAsync(writer, set.Exempt, cancellationToken);
            writer.BeginActive();
            await WriteListAsync(writer, set.Active, cancellationToken);
        }
        else
        {
            writer.BeginActive();
            await WriteListAsync(writer, set.Active, cancellationToken);
            writer.BeginExempt();
            await WriteListAsync(writer, set.Exempt, cancellationToken);
        }

        return await writer.CompleteAsync(SampleDay, Rounds, set.Masks, cancellationToken);
    }

    private static async Task WriteListAsync(BinaryDayWriter writer, byte[][] hashes, CancellationToken cancellationToken)
    {
        var bytes = hashes.SelectMany(hash => hash).ToArray();
        await writer.WriteAsync(bytes, 0, bytes.Length, cancellationToken);
    }

    // The reference: the first candidate either list holds, the active list first, as two HashSets say.
    private static void Compare(string name, DayLookup lookup, WhiteListFlatFileHash[] candidates, HashSet<WhiteListFlatFileHash> active,
        HashSet<WhiteListFlatFileHash> exempt, List<string> mismatches)
    {
        var expected = WhiteListFlatFileMatch.None;
        for (var i = 0; i < candidates.Length; i++)
        {
            if (active.Contains(candidates[i]))
            {
                expected = WhiteListFlatFileMatch.Active(i);
                break;
            }

            if (exempt.Contains(candidates[i]))
            {
                expected = WhiteListFlatFileMatch.Exempt(i);
                break;
            }
        }

        var actual = lookup.Find(candidates);
        if (!actual.IsSuccess || !actual.Value.Equals(expected))
        {
            var bytes = new byte[WhiteListFlatFileHash.Size];
            candidates[0].CopyTo(bytes);
            var answer = actual.IsSuccess ? actual.Value.ToString() : actual.Errors[0].Message;
            mismatches.Add(Invariant($"{name}: {candidates.Length} candidate(s) from {Hex(bytes)}: expected {expected}, got {answer}"));
        }
    }

    // The distinct hashes of the generated numbers, sorted as a list.
    private static byte[][] Hashes(DoNotSize<ulong>[] values) => StoreDays.Sorted(values.Select(value => value.Item).Distinct().Select(HashFrom).ToArray());

    // A hash from a generated number, which it holds in bytes 2 to 9 (distinct numbers, distinct hashes). An even number goes to one of the
    // four first or four last index slots, so buckets hold several hashes and both end slots are used; an odd one to the slot of its top
    // 16 bits, anywhere in the index. FsCheck shrinks a number towards 0: the first slot.
    private static byte[] HashFrom(ulong value)
    {
        var hash = new byte[WhiteListFlatFileHash.Size];
        BinaryPrimitives.WriteUInt64BigEndian(hash.AsSpan(2), value);
        var slot = (int)(value >> 1) & 7;
        var prefix = (value & 1) == 1 ? (int)(value >> 48) : slot < 4 ? slot : BinaryDayFormat.IndexEntries - 8 + slot;
        hash[0] = (byte)(prefix >> 8);
        hash[1] = (byte)prefix;
        return hash;
    }

    // The hash one above (step 1) or one below (step -1) as a 512-bit big-endian number, wrapping around at the ends.
    private static byte[] Neighbour(byte[] hash, int step)
    {
        var next = (byte[])hash.Clone();
        for (var i = next.Length - 1; i >= 0; i--)
        {
            var carries = next[i] == (step > 0 ? byte.MaxValue : byte.MinValue);
            next[i] = unchecked((byte)(next[i] + step));
            if (!carries)
                break;
        }

        return next;
    }

    // The highest hash: 64 bytes of 0xFF, the last slot's last possible hash.
    private static byte[] Highest() => Enumerable.Repeat(byte.MaxValue, WhiteListFlatFileHash.Size).ToArray();

    private static Config PropertyConfig()
    {
        var config = Config.QuickThrowOnFailure.WithQuietOnSuccess(true);
        var cases = Environment.GetEnvironmentVariable(CasesVariable);
        var replay = Environment.GetEnvironmentVariable(ReplayVariable);
        config = config.WithMaxTest(string.IsNullOrEmpty(cases) ? FixedCases : int.Parse(cases, CultureInfo.InvariantCulture));
        if (!string.IsNullOrEmpty(replay))
        {
            var parts = replay.Split(',').Select(part => ulong.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
            if (parts.Length != 3)
                throw new InvalidOperationException(ReplayVariable + " takes the seed, gamma and size of FsCheck's \"Replay directly at failing step\" line.");
            return config.WithReplay(parts[0], parts[1], checked((int)parts[2]));
        }

        return string.IsNullOrEmpty(cases) ? config.WithReplay(FixedSeed, FixedGamma) : config.WithNoReplay();
    }

    // A day's lists (sorted, distinct), its masks, and the order the writer gets the lists in.
    private sealed record DaySet(byte[][] Active, byte[][] Exempt, string[] Masks, bool ExemptFirst);
}
