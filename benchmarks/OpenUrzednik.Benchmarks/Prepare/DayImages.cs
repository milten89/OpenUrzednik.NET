using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;

namespace OpenUrzednik.Benchmarks.Prepare;

/// <summary>
/// What <c>prepare</c> builds from a day's binary file, the same for synthetic and real data: the known hits and misses, the SQLite
/// image and the compressed binaries of the cold-cache ideas.
/// </summary>
internal static class DayImages
{
    internal const int HitsPerList = 65_536;
    internal const int MissCount = 65_536;

    /// <summary>Decodes the JSON into the binary day file through the package's decoder; the decode must succeed.</summary>
    internal static async Task DecodeJsonAsync(string jsonPath, string binaryPath, DateOnly day)
    {
        var temporary = binaryPath + ".tmp";
        PathUtil.DeleteQuietly(temporary);
        using (var json = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
        {
            var result = await JsonDayDecoder.DecodeAsync(json, temporary, day, CancellationToken.None).ConfigureAwait(false);
            if (result.IsFailure)
                throw new InvalidOperationException("The package's decoder rejected the JSON: " + result.Errors[0].Message);
        }

        PathUtil.DeleteQuietly(binaryPath);
        File.Move(temporary, binaryPath);
    }

    /// <summary>Builds every image from the binary day file, timing each step.</summary>
    internal static async Task BuildAsync(string directory, int seed, TextWriter log)
    {
        var day = DayFile.Open(DataSet.BinaryPathIn(directory));

        var stopwatch = Stopwatch.StartNew();
        var queries = await BuildQueriesAsync(day, seed).ConfigureAwait(false);
        queries.Save(DataSet.QueriesPathIn(directory));
        Step(log, "queries", stopwatch, DataSet.QueriesPathIn(directory));

        var sqlite = PathUtil.Join(directory, "day.sqlite");
        stopwatch.Restart();
        await SqliteImage.BuildAsync(day, sqlite).ConfigureAwait(false);
        Step(log, "SQLite image", stopwatch, sqlite);

        var gzip = PathUtil.Join(directory, "day.bin.gz");
        stopwatch.Restart();
        Compress(day.Path, gzip, static output => new GZipStream(output, CompressionLevel.Optimal));
        Step(log, "GZip image", stopwatch, gzip);

        var brotli = PathUtil.Join(directory, "day.bin.br");
#if NET
        stopwatch.Restart();
        Compress(day.Path, brotli, static output => new BrotliStream(output, CompressionLevel.Optimal));
        Step(log, "Brotli image", stopwatch, brotli);
#else
        PathUtil.DeleteQuietly(brotli);
        await log.WriteLineAsync("  Brotli image: skipped (no BrotliStream on .NET Framework; prepare on .NET to build it)").ConfigureAwait(false);
#endif
    }

    /// <summary>
    /// Hits drawn at random positions of each list, and random hashes confirmed absent from both lists by one merge pass over each
    /// sorted list (independent of every store).
    /// </summary>
    internal static async Task<QuerySet> BuildQueriesAsync(DayFile day, int seed)
    {
        var random = new Random(seed ^ 0x5EED);
        var activeHits = ReadAt(day, WhiteListFlatFileList.Active, random, HitsPerList);
        var exemptHits = ReadAt(day, WhiteListFlatFileList.Exempt, random, HitsPerList);

        // A store searches the active list first: an exempt hit that the active list holds too would be answered as active.
        var exemptInActive = new bool[exemptHits.Length];
        await MarkPresentAsync(day, WhiteListFlatFileList.Active, exemptHits, exemptInActive).ConfigureAwait(false);
        exemptHits = exemptHits.Where((_, i) => !exemptInActive[i]).ToArray();

        var candidates = new WhiteListFlatFileHash[MissCount];
        var bytes = new byte[WhiteListFlatFileHash.Size];
        for (var i = 0; i < candidates.Length; i++)
        {
            random.NextBytes(bytes);
            candidates[i] = WhiteListFlatFileHash.FromBytes(bytes);
        }

        var present = new bool[candidates.Length];
        await MarkPresentAsync(day, WhiteListFlatFileList.Active, candidates, present).ConfigureAwait(false);
        await MarkPresentAsync(day, WhiteListFlatFileList.Exempt, candidates, present).ConfigureAwait(false);
        var misses = candidates.Where((_, i) => !present[i]).ToArray();
        return new QuerySet(activeHits, exemptHits, misses);
    }

    /// <summary>Sets <paramref name="present"/> for each of <paramref name="hashes"/> the list holds, in one sequential pass.</summary>
    internal static async Task MarkPresentAsync(DayFile day, WhiteListFlatFileList list, WhiteListFlatFileHash[] hashes, bool[] present)
    {
        var order = Enumerable.Range(0, hashes.Length).ToArray();
        Array.Sort(order, (a, b) => hashes[a].CompareTo(hashes[b]));
        using var reader = day.OpenReader(list);
        var batch = new WhiteListFlatFileHash[4096];
        var next = 0;
        int read;
        while (next < order.Length && (read = await reader.ReadAsync(batch).ConfigureAwait(false)) != 0)
        {
            for (var i = 0; i < read && next < order.Length; i++)
            {
                while (next < order.Length && hashes[order[next]].CompareTo(batch[i]) < 0)
                    next++;
                while (next < order.Length && hashes[order[next]].Equals(batch[i]))
                    present[order[next++]] = true;
            }
        }
    }

    private static WhiteListFlatFileHash[] ReadAt(DayFile day, WhiteListFlatFileList list, Random random, int count)
    {
        var listCount = day.Count(list);
        if (listCount == 0)
            return [];

        var hashes = new WhiteListFlatFileHash[count];
        var bytes = new byte[WhiteListFlatFileHash.Size];
        using var file = new FileStream(day.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
        for (var i = 0; i < count; i++)
        {
            var position = (long)(random.NextDouble() * listCount);
            file.Position = day.ListOffset(list) + (position * WhiteListFlatFileHash.Size);
            DayFile.ReadExactly(file, bytes, bytes.Length);
            hashes[i] = WhiteListFlatFileHash.FromBytes(bytes);
        }

        return hashes;
    }

    private static void Compress(string source, string target, Func<Stream, Stream> compressor)
    {
        var temporary = target + ".tmp";
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        using (var compressed = compressor(output))
            input.CopyTo(compressed, 1 << 20);
        PathUtil.DeleteQuietly(target);
        File.Move(temporary, target);
    }

    private static void Step(TextWriter log, string name, Stopwatch stopwatch, string path)
        => log.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0}: {1:N1} s, {2:N0} bytes", name, stopwatch.Elapsed.TotalSeconds, DataSet.SizeOf(path)));
}
