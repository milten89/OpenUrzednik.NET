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
// block only when one is full, so the days below fill a block (40 KiB here, 1 MiB in production) at the await each case names. A block
// of 40 KiB takes each index (256 KiB) in about seven blocks, with fewer runs for each case than 8 KiB blocks (68 calls); and it divides the
// 520 KiB of a day with empty lists up to its table, so that the zeros end on a block's end.
public partial class BinaryDayWriterTest
{
    private const int SmallBlockLength = 10 * BinaryDayFormat.HeaderLength;

    // The first block holds the file after the header: 36 KiB, or 576 hashes.
    private const int HashesInFirstBlock = (SmallBlockLength - BinaryDayFormat.HeaderLength) / WhiteListFlatFileHash.Size;

    // The masks follow the list and the two indexes: with this many hashes in the active list, they start one hash before a block's end,
    // so that three masks (78 bytes) cross it.
    private const int HashesBeforeMasksAcrossBlockEnd =
        (SmallBlockLength - ((BinaryDayFormat.HeaderLength + (2 * BinaryDayFormat.IndexLength)) % SmallBlockLength) - WhiteListFlatFileHash.Size)
        / WhiteListFlatFileHash.Size;

    private static readonly string[] Masks = [Mask, Mask, Mask];

    [Theory]
    [InlineData(HashesInFirstBlock, 0, false)] // the active list's write fills a block
    [InlineData(HashesBeforeMasksAcrossBlockEnd, 0, false)] // the masks cross the block's end
    [InlineData(0, 0, false)] // the zeros before the table end on the block's end
    [InlineData(0, HashesInFirstBlock, true)] // the side file's copy fills a block
    public async Task WriteAsync_InASynchronizationContext_NeverResumesOnIt(int activeCount, int exemptCount, bool exemptFirst)
    {
        // Arrange: the indexes cross many blocks, so the awaits after the lists are covered by each case.
        var faker = new Faker().WithConstantSeed();
        var active = SortedHashes(faker, activeCount).SelectMany(h => h).ToArray();
        var exempt = SortedHashes(faker, exemptCount).SelectMany(h => h).ToArray();
        var counted = await WriteOnContextAsync(active, exempt, exemptFirst, new YieldSchedule(0, held: true));
        counted.Directory.Dispose();
        var calls = counted.Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, info, _, directory) = await WriteOnContextAsync(active, exempt, exemptFirst, new YieldSchedule(yieldAt, held: true));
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

        // The call returns when the writer awaits the late one, so the awaits before it ran on the context and the continuation is
        // registered: only then does the late call finish, with no timer, and the same on every run.
        var posts = await CountingSynchronizationContext.CountPostsAsync(() =>
        {
            try
            {
                return write = WriteDayAsync(writer, active, exempt, exemptFirst);
            }
            finally
            {
                schedule.Release();
            }
        });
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
