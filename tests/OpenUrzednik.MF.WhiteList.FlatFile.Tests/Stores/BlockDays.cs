using Bogus;

using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;
using OpenUrzednik.TestCommon;
using OpenUrzednik.TestCommon.Extensions;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The day of the per-block checks (#506) and what both read methods' tests do with it: 200 active hashes (blocks 0 to 3 of the file,
// 64 hashes each) and 100 exempt ones (blocks 3 and 4), so lookups read different blocks; block b starts at 4096 + 4096 * b.
internal static class BlockDays
{
    internal const int ActiveCount = 200;
    internal const int ExemptCount = 100;

    // The threads of the concurrent first lookups.
    internal const int ThreadCount = 8;

    // Looks the probes up on ThreadCount threads of their own (LongRunning), released together, each in another order; the spin waits
    // only for the other threads to start.
    internal static async Task<List<(int Probe, string Outcome)>> LookUpConcurrentlyAsync(FileDayLookup lookup, WhiteListFlatFileHash[] active,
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

    internal static long BlockOffset(long block) => BinaryDayFormat.HeaderLength + (block * BinaryDayFormat.BlockSize);

    // A day of ActiveCount active and ExemptCount exempt hashes in a file of its own; `shape` may change the active hashes (kept
    // sorted) before the day is written.
    internal static async Task<(string Path, WhiteListFlatFileHash[] Active, WhiteListFlatFileHash[] Exempt)> CreateAsync(TempDirectory directory,
        Action<byte[][]>? shape = null)
    {
        var faker = new Faker().WithConstantSeed();
        var active = FlatFileSamples.SortedHashes(faker, ActiveCount);
        shape?.Invoke(active);
        var exempt = FlatFileSamples.SortedHashes(faker, ExemptCount);
        using var day = await StoreDays.SyntheticAsync(directory, active, exempt, "day-" + Guid.NewGuid().ToString("N") + ".bin");
        var path = directory.File("copy-" + Guid.NewGuid().ToString("N") + ".bin");
        File.Copy(day.CurrentPath, path);
        return (path, active.Select(StoreDays.Hash).ToArray(), exempt.Select(StoreDays.Hash).ToArray());
    }

    // A day of ActiveCount active and ExemptCount exempt hashes whose `blocks` no longer match the block table (byte 8 of each changed),
    // opened with them as the refresher's last resort opens a damaged archive (#553); the caller disposes the day.
    internal static async Task<(WhiteListFlatFileDay Day, WhiteListFlatFileHash[] Active, WhiteListFlatFileHash[] Exempt)> DamagedDayAsync(
        TempDirectory directory, params long[] blocks)
    {
        var (path, active, exempt) = await CreateAsync(directory);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        foreach (var block in blocks)
            bytes[BlockOffset(block) + 8] ^= 0x01;
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        BinaryDayInfo info;
        using (var file = File.OpenRead(path))
            info = (await BinaryDayValidator.ValidateDamagedAsync(file, FlatFileSamples.SampleDay, secondThread: false, TestContext.Current.CancellationToken)).Value;
        info.DamagedBlocks.ShouldBe(blocks);
        return (new WhiteListFlatFileDay(path, info), active, exempt);
    }

    internal static BinaryDayLayout Layout(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(0, BinaryDayFormat.HeaderLength);
        BinaryDayHeader.TryRead(header, out var read).ShouldBeNull();
        return read.Layout;
    }

    internal static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }

    // Writes the file's block table and header checksum anew (DayCorruptions.RewriteChecksum), as a deliberate rewrite would.
    internal static void RewriteChecksums(string path)
    {
        var bytes = File.ReadAllBytes(path);
        DayCorruptions.RewriteChecksum(bytes);
        File.WriteAllBytes(path, bytes);
    }

    // Changes byte 40 of active hash `index`, leaving the table and the header as they were.
    internal static void FlipActive(string path, int index)
    {
        var offset = BinaryDayFormat.ActiveListOffset + (index * WhiteListFlatFileHash.Size) + 40;
        var bytes = File.ReadAllBytes(path);
        Overwrite(path, offset, [(byte)(bytes[offset] ^ 0x01)]);
    }

    // Hashes 63 and 64 become one prefix's: hash 64 takes hash 63's bytes, one more in the last byte.
    internal static void SharePrefixAcrossTheBoundary(byte[][] active)
    {
        active[63][WhiteListFlatFileHash.Size - 1] = 0;
        active[64] = (byte[])active[63].Clone();
        active[64][WhiteListFlatFileHash.Size - 1] = 1;
    }

    // A hash whose prefix neither list holds, with a bucket that starts between active hashes 1 and 63 (inside block 0).
    internal static WhiteListFlatFileHash AbsentInBlockZero(WhiteListFlatFileHash[] active, WhiteListFlatFileHash[] exempt)
    {
        var used = active.Concat(exempt).Select(Prefix).ToHashSet();
        var prefix = Enumerable.Range(Prefix(active[1]) + 1, Prefix(active[63]) - Prefix(active[1]) - 1).First(candidate => !used.Contains(candidate));
        var bytes = new byte[WhiteListFlatFileHash.Size];
        bytes[0] = (byte)(prefix >> 8);
        bytes[1] = (byte)prefix;
        return StoreDays.Hash(bytes);
    }

    internal static int Prefix(WhiteListFlatFileHash hash)
    {
        var bytes = new byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        return DayCorruptions.Prefix(bytes);
    }
}
