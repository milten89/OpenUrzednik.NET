using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

public sealed partial class MappedDayLookupTest : IDisposable
{
    private readonly TempDirectory _directory = new();

    // The most hashes one span holds: int.MaxValue / 64 bytes, 2^25 - 1.
    private const long MaxBucket = 33_554_431;

    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task OpenRead_DayFile_ReadsTheMappedFile()
    {
        // Arrange
        var (path, _, _) = await MinistryCopyAsync();
        using var lookup = MappedDayLookup.Open(path, ArchiveFixtures.Day).Value;

        // Act
        using var stream = lookup.OpenRead();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, 81920, TestContext.Current.CancellationToken);

        // Assert
        copy.ToArray().ShouldBe(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(64, 1)]
    [InlineData(65, 2)]
    [InlineData(130, 3)]
    [InlineData(2_101_441, 32_836)]
    public void BitmapWords_BlockCount_IsTheWordsOfOneBitEach(long blockCount, int expected)
    {
        // Act
        var words = MappedDayLookup.BitmapWords(blockCount);

        // Assert
        words.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(5, 9, 9)]
    [InlineData(0, MaxBucket, 1L << 26)]
    [InlineData(1, MaxBucket + 1, 1L << 26)]
    public void IsBucket_InsideTheListAndASpan_IsTrue(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeTrue();
    }

    [Theory]
    [InlineData(6, 5, 9)]
    [InlineData(5, 10, 9)]
    [InlineData(0, MaxBucket + 1, 1L << 26)]
    public void IsBucket_ReversedPastTheListOrTooLongForASpan_IsFalse(long start, long end, long count)
    {
        // Act & Assert
        MappedDayLookup.IsBucket(start, end, count).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 0x0000_0000_0000_0000UL)]
    [InlineData(1, 0x0001_0000_0000_0000UL)]
    [InlineData(0x1234, 0x1234_0000_0000_0000UL)]
    [InlineData(0xFFFF, 0xFFFF_0000_0000_0000UL)]
    public void BucketLowKey_Prefix_IsThePrefixThenZeros(int prefix, ulong expected)
    {
        // Act & Assert
        MappedDayLookup.BucketLowKey(prefix).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0x0000_0000_0000_0000UL, 0x0000_FFFF_FFFF_FFFFUL)]
    [InlineData(0x0001_0000_0000_0000UL, 0x0001_FFFF_FFFF_FFFFUL)]
    [InlineData(0x1234_0000_0000_0000UL, 0x1234_FFFF_FFFF_FFFFUL)]
    [InlineData(0xFFFF_0000_0000_0000UL, 0xFFFF_FFFF_FFFF_FFFFUL)]
    public void BucketHighKey_LowKey_IsThePrefixThenOnes(ulong lowKey, ulong expected)
    {
        // Act & Assert
        MappedDayLookup.BucketHighKey(lowKey).ShouldBe(expected);
    }

    // The day of the per-block checks (#506): 200 active hashes (blocks 0 to 3 of the file, 64 hashes each) and 100 exempt ones
    // (blocks 3 and 4), so lookups read different blocks; block b starts at 4096 + 4096 * b.
    private const int BlockDayActiveCount = 200;
    private const int BlockDayExemptCount = 100;

    // The threads of the concurrent first lookups.
    private const int ThreadCount = 8;

    // Looks the probes up on ThreadCount threads of their own (LongRunning), released together, each in another order; the spin waits
    // only for the other threads to start.
    private static async Task<List<(int Probe, string Outcome)>> LookUpConcurrentlyAsync(MappedDayLookup lookup, WhiteListFlatFileHash[] active,
        int[] probes)
    {
        var go = 0;
        var lookups = Enumerable.Range(0, ThreadCount).Select(thread => Task.Factory.StartNew(() =>
        {
            while (Volatile.Read(ref go) == 0)
                Thread.SpinWait(20);
            return Enumerable.Range(0, probes.Length).Select(i => probes[(i + thread) % probes.Length])
                .Select(probe => (Probe: probe, Outcome: Outcome(lookup.Find([active[probe]])))).ToArray();
        }, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        var all = Task.WhenAll(lookups);
        Volatile.Write(ref go, 1);
        var ended = await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(30), TimeProvider.System, TestContext.Current.CancellationToken));
        ended.ShouldBeSameAs(all, "the lookups didn't end in time");
        return (await all).SelectMany(results => results).ToList();
    }

    // Valid for an active match, else the error's outcome key (DayCorruptions.Outcome).
    private static string Outcome(Core.OpenUrzednikResult<WhiteListFlatFileMatch> result)
        => result.IsSuccess && result.Value != WhiteListFlatFileMatch.Active(0) ? "unexpected " + result.Value : DayCorruptions.Outcome(result);

    private static long BlockOffset(long block) => BinaryDayFormat.HeaderLength + (block * BinaryDayFormat.BlockSize);

    // A day of BlockDayActiveCount active and BlockDayExemptCount exempt hashes in a file of its own; `shape` may change the active
    // hashes (kept sorted) before the day is written.
    private async Task<(string Path, WhiteListFlatFileHash[] Active, WhiteListFlatFileHash[] Exempt)> BlockDayAsync(Action<byte[][]>? shape = null)
    {
        var faker = new Faker().WithConstantSeed();
        var active = FlatFileSamples.SortedHashes(faker, BlockDayActiveCount);
        shape?.Invoke(active);
        var exempt = FlatFileSamples.SortedHashes(faker, BlockDayExemptCount);
        using var day = await StoreDays.SyntheticAsync(_directory, active, exempt, "day-" + Guid.NewGuid().ToString("N") + ".bin");
        var path = _directory.File("copy-" + Guid.NewGuid().ToString("N") + ".bin");
        File.Copy(day.CurrentPath, path);
        return (path, active.Select(StoreDays.Hash).ToArray(), exempt.Select(StoreDays.Hash).ToArray());
    }

    // Changes byte 40 of active hash `index`, leaving the table and the header as they were.
    private static void FlipActive(string path, int index)
    {
        var offset = BinaryDayFormat.ActiveListOffset + (index * WhiteListFlatFileHash.Size) + 40;
        var bytes = File.ReadAllBytes(path);
        Overwrite(path, offset, [(byte)(bytes[offset] ^ 0x01)]);
    }

    // Hashes 63 and 64 become one prefix's: hash 64 takes hash 63's bytes, one more in the last byte.
    private static void SharePrefixAcrossTheBoundary(byte[][] active)
    {
        active[63][WhiteListFlatFileHash.Size - 1] = 0;
        active[64] = (byte[])active[63].Clone();
        active[64][WhiteListFlatFileHash.Size - 1] = 1;
    }

    // A hash whose prefix neither list holds, with a bucket that starts between active hashes 1 and 63 (inside block 0).
    private static WhiteListFlatFileHash AbsentInBlockZero(WhiteListFlatFileHash[] active, WhiteListFlatFileHash[] exempt)
    {
        var used = active.Concat(exempt).Select(Prefix).ToHashSet();
        var prefix = Enumerable.Range(Prefix(active[1]) + 1, Prefix(active[63]) - Prefix(active[1]) - 1).First(candidate => !used.Contains(candidate));
        var bytes = new byte[WhiteListFlatFileHash.Size];
        bytes[0] = (byte)(prefix >> 8);
        bytes[1] = (byte)prefix;
        return StoreDays.Hash(bytes);
    }

    private static int Prefix(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return DayCorruptions.Prefix(bytes);
    }
}
