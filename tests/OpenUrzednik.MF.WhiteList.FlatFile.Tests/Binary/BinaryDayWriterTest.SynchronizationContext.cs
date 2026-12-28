using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

using static System.FormattableString;
using static OpenUrzednik.MF.WhiteList.FlatFile.Tests.FlatFileSamples;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Binary;

// Library code awaits with ConfigureAwait(false): a day written on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one read or write of the files late, so every await on the way to it starts on the caller's context. The writer awaits a
// block only when one is full, so the days below fill a block (8 KiB here, 1 MiB in production) at the await each case names.
public partial class BinaryDayWriterTest
{
    private const int SmallBlockLength = 2 * BinaryDayFormat.HeaderLength;

    // The first block holds 4,096 bytes of the file after the header: 64 hashes.
    private const int HashesInFirstBlock = 64;

    // Three masks (78 bytes), so that the list of 63 hashes leaves the masks across the end of the block.
    private static readonly string[] Masks = [Mask, Mask, Mask];

    [Theory]
    [InlineData(HashesInFirstBlock, 0, false)] // the active list's write fills a block
    [InlineData(HashesInFirstBlock - 1, 0, false)] // the masks cross the block's end
    [InlineData(0, 0, false)] // the zeros before the table end on the block's end
    [InlineData(0, HashesInFirstBlock, true)] // the side file's copy fills a block
    public async Task WriteAsync_InASynchronizationContext_NeverResumesOnIt(int activeCount, int exemptCount, bool exemptFirst)
    {
        // Arrange: the indexes cross many blocks, so the awaits after the lists are covered by each case.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, activeCount).SelectMany(h => h).ToArray();
        var exempt = SortedHashes(faker, exemptCount).SelectMany(h => h).ToArray();
        var counted = await WriteOnContextAsync(active, exempt, exemptFirst, new YieldSchedule(0));
        counted.Directory.Dispose();
        var calls = counted.Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, info, _, directory) = await WriteOnContextAsync(active, exempt, exemptFirst, new YieldSchedule(yieldAt));
            using var scope = directory;

            // Assert
            posts.ShouldBe(0, Invariant($"call {yieldAt} of {calls}"));
            info.ActiveCount.ShouldBe(activeCount);
            info.ExemptCount.ShouldBe(exemptCount);
        }

        calls.ShouldBeGreaterThan(10);
    }

    private static async Task<(int Posts, BinaryDayInfo Info, YieldSchedule Schedule, TempDirectory Directory)> WriteOnContextAsync(
        byte[] active, byte[] exempt, bool exemptFirst, YieldSchedule schedule)
    {
        var directory = new TempDirectory();
        var path = directory.File("day.bin");
        using var writer = new BinaryDayWriter(path, file => new YieldingStream(file, schedule), SmallBlockLength);
        Task<BinaryDayInfo>? write = null;
        var posts = await CountingSynchronizationContext.CountPostsAsync(() => write = WriteDayAsync(writer, active, exempt, exemptFirst));
        return (posts, await write!, schedule, directory);
    }

    // The awaits are ConfigureAwait(false) too: they are the test's, not the writer's, and mustn't post to the context themselves.
    private static async Task<BinaryDayInfo> WriteDayAsync(BinaryDayWriter writer, byte[] active, byte[] exempt, bool exemptFirst)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        if (exemptFirst)
        {
            writer.BeginExempt();
            await writer.WriteAsync(exempt, 0, exempt.Length, cancellationToken).ConfigureAwait(false);
            writer.BeginActive();
            await writer.WriteAsync(active, 0, active.Length, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            writer.BeginActive();
            await writer.WriteAsync(active, 0, active.Length, cancellationToken).ConfigureAwait(false);
            writer.BeginExempt();
            await writer.WriteAsync(exempt, 0, exempt.Length, cancellationToken).ConfigureAwait(false);
        }

        return await writer.CompleteAsync(SampleDay, 1, Masks, cancellationToken).ConfigureAwait(false);
    }
}
