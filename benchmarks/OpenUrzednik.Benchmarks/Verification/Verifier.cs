using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

using OpenUrzednik.Benchmarks.Components;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.Benchmarks.Prepare;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Verification;

/// <summary>A wrong answer of a store or a component: the benchmark or <c>verify</c> stops on it.</summary>
internal sealed class VerificationException : Exception
{
    public VerificationException()
    {
    }

    public VerificationException(string message)
        : base(message)
    {
    }

    public VerificationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// <c>verify</c>: every prototype store and every component the benchmarks measure, checked against the data set's known answers
/// before any number is trusted. The quick checks also run in the benchmarks' <c>[GlobalSetup]</c> and after their iterations.
/// </summary>
internal sealed partial class Verifier(DataSet data, TextWriter log)
{
    private static readonly bool[] BothOrders = [false, true];

    private int _failures;
    private int _skipped;

    internal static async Task<int> RunAsync(CommandOptions options)
    {
        // --alternatives: only the prototypes of #464 (Verifier.Alternatives.cs), without the slow pipeline checks of #362; --integrity:
        // only #505's (Verifier.Integrity.cs).
        var alternativesOnly = options.Has("--alternatives");
        var integrityOnly = options.Has("--integrity");
        options.ThrowIfUnknown();
        var data = DataSet.OpenCurrent();
        Console.WriteLine("Verifying " + data.Describe());
        Console.WriteLine("Runtime: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
        var verifier = new Verifier(data, Console.Out);
        if (integrityOnly)
            await verifier.RunIntegrityAsync().ConfigureAwait(false);
        else if (alternativesOnly)
            await verifier.RunAlternativesAsync().ConfigureAwait(false);
        else
            await verifier.RunAllAsync().ConfigureAwait(false);
        return verifier._failures == 0 ? 0 : 1;
    }

    /// <summary>Every hit is found in its list, every miss in neither, and the batches return the first candidate found.</summary>
    internal static void CheckStore(IHashStore store, QuerySet queries, string name)
    {
        foreach (var hit in queries.ActiveHits)
            Expect(store.Find(hit) == WhiteListFlatFileList.Active, name + ": an active hit wasn't found in the active list");
        foreach (var hit in queries.ExemptHits)
            Expect(store.Find(hit) == WhiteListFlatFileList.Exempt, name + ": an exempt hit wasn't found in the exempt list");
        foreach (var miss in queries.Misses)
            Expect(store.Find(miss) == WhiteListFlatFileList.None, name + ": a miss was found");

        var candidates = new WhiteListFlatFileHash[QuerySet.CandidateCount];
        for (var group = 0; group < queries.CandidateGroups; group++)
        {
            Expect(store.FindFirst(queries.Candidates(group), out var none) == -1 && none == WhiteListFlatFileList.None,
                name + ": a group of misses had a match");

            // One hit, then two (the lower one wins), at positions that move with the group.
            queries.Candidates(group).CopyTo(candidates);
            var first = group % QuerySet.CandidateCount;
            candidates[first] = queries.ExemptHits[group % queries.ExemptHits.Length];
            Expect(store.FindFirst(candidates, out var list) == first && list == WhiteListFlatFileList.Exempt,
                name + ": a batch with one exempt hit didn't return it");
            if (first + 1 < candidates.Length)
            {
                candidates[QuerySet.CandidateCount - 1] = queries.ActiveHits[group % queries.ActiveHits.Length];
                Expect(store.FindFirst(candidates, out list) == first && list == WhiteListFlatFileList.Exempt,
                    name + ": a batch with two hits didn't return the first");
            }
        }
    }

    /// <summary>A decode, restore or validation returned the data set's day.</summary>
    internal static void CheckDay(OpenUrzednikResult<BinaryDayInfo> result, DataSet data, string what)
    {
        Expect(result.IsSuccess, what + " failed: " + (result.IsFailure ? result.Errors[0].Message : ""));
        var info = result.Value;
        Expect(info.ActiveCount == data.ActiveCount && info.ExemptCount == data.ExemptCount && info.Masks.Count == data.MaskCount,
            what + " returned other counts than the data set's");
    }

    internal static void CheckDay(WhiteListFlatFileDay day, DataSet data, string what)
        => Expect(day.ActiveCount == data.ActiveCount && day.ExemptCount == data.ExemptCount && day.Masks.Count == data.MaskCount,
            what + " returned other counts than the data set's");

    /// <summary>Both files hold the same bytes.</summary>
    internal static void CheckSameFile(string expected, string actual, string what)
    {
        Expect(new FileInfo(expected).Length == new FileInfo(actual).Length, what + ": the lengths differ");
        using var a = new FileStream(expected, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var b = new FileStream(actual, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        var left = new byte[1 << 20];
        var right = new byte[1 << 20];
        int read;
        while ((read = a.Read(left, 0, left.Length)) != 0)
        {
            DayFile.ReadExactly(b, right, read);
            Expect(left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, read)), what + ": the bytes differ");
        }
    }

    internal static void Expect(bool condition, string message)
    {
        if (!condition)
            throw new VerificationException(message);
    }

    /// <summary>The download benchmark's payload: the archive when there is one, else the binary day file.</summary>
    internal static string DownloadPayloadPath(DataSet data) => data.HasArchive ? data.ArchivePath : data.BinaryPath;

    internal static byte[] Sha256Of(string path)
    {
        using var sha = SHA256.Create();
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return sha.ComputeHash(file);
    }

    private static string Megabytes(long bytes) => (bytes / 1e6).ToString("N1", CultureInfo.InvariantCulture) + " MB";

    private async Task RunAllAsync()
    {
        var work = data.PrepareWorkDirectory("verify");
        var day = DayFile.Open(data.BinaryPath);
        var queries = QuerySet.Load(data.QueriesPath);

        await CheckDayFilesAsync(work).ConfigureAwait(false);
        await CheckArchiveAsync(work).ConfigureAwait(false);
        await CheckCompressedImagesAsync(work).ConfigureAwait(false);
        await CheckQueriesAsync(day, queries).ConfigureAwait(false);

        foreach (var kind in HashStores.All)
        {
            await CheckAsync("store " + kind, () =>
            {
                using var store = HashStores.Open(kind, data);
                CheckStore(store, queries, kind.ToString());
                return Task.FromResult<string?>(Megabytes(store.SizeInBytes));
            }).ConfigureAwait(false);
        }

        await CheckReaderAndWriterAsync(day, work).ConfigureAwait(false);
        await CheckHashAndHexAsync(day, queries).ConfigureAwait(false);
        await CheckDownloadAsync(work).ConfigureAwait(false);
        await CheckAlternativesAsync(day, queries, work).ConfigureAwait(false);

        await log.WriteLineAsync().ConfigureAwait(false);
        await log.WriteLineAsync(_failures == 0
            ? string.Format(CultureInfo.InvariantCulture, "verify: all checks passed ({0} skipped)", _skipped)
            : string.Format(CultureInfo.InvariantCulture, "verify: {0} check(s) FAILED", _failures)).ConfigureAwait(false);
    }

    // The validator, the JSON decoder and the archive checksum.
    private async Task CheckDayFilesAsync(string work)
    {
        await CheckAsync("binary day file (BinaryDayValidator)", async () =>
        {
            using var file = new FileStream(data.BinaryPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.Asynchronous);
            CheckDay(await BinaryDayValidator.ValidateAsync(file, data.Day, false, CancellationToken.None).ConfigureAwait(false), data, "the validator");
            return Megabytes(file.Length);
        }).ConfigureAwait(false);

        await CheckAsync("JSON -> binary day file (JsonDayDecoder)", async () =>
        {
            var output = Path.Join(work, "json.bin");
            await DayImages.DecodeJsonAsync(data.JsonPath, output, data.Day).ConfigureAwait(false);
            CheckSameFile(data.BinaryPath, output, "the decoded JSON");
            PathUtil.DeleteQuietly(output);
            return "same bytes as day.bin";
        }).ConfigureAwait(false);

        await CheckAsync("archive checksum (SHA-512 of the JSON against .sha512sum)", async () =>
        {
            var expected = new byte[64];
            Expect(Sha512Sum.TryParse(await File.ReadAllBytesAsync(data.ChecksumPath).ConfigureAwait(false), expected), "the .sha512sum entry holds no checksum");
            using var sha = SHA512.Create();
            using var json = new FileStream(data.JsonPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
            Expect((await sha.ComputeHashAsync(json).ConfigureAwait(false)).AsSpan().SequenceEqual(expected), "the JSON doesn't match its .sha512sum");
            return "match";
        }).ConfigureAwait(false);
    }

    // The three 7z paths, or a skip when the data set has no archive.
    private async Task CheckArchiveAsync(string work)
    {
        if (!data.HasArchive)
        {
            Skip("the 7z checks", "no archive in the data set (7-Zip wasn't found by prepare)");
            return;
        }

        await CheckAsync("7z -> binary day file, streaming (ArchiveDecoder)", async () =>
        {
            var output = Path.Join(work, "archive.bin");
            CheckDay(await ArchiveReading.StreamAsync(data.ArchivePath, output, data.Day).ConfigureAwait(false), data, "the archive decoder");
            CheckSameFile(data.BinaryPath, output, "the decoded archive");
            PathUtil.DeleteQuietly(output);
            return "same bytes as day.bin";
        }).ConfigureAwait(false);

        await CheckAsync("7z -> JSON on disk -> binary day file (SharpCompress, then JsonDayDecoder)", async () =>
        {
            var json = Path.Join(work, "extracted.json");
            var output = Path.Join(work, "extracted.bin");
            CheckDay(await ArchiveReading.ExtractThenDecodeAsync(data.ArchivePath, json, output, data.Day).ConfigureAwait(false), data, "extract, then decode");
            CheckSameFile(data.JsonPath, json, "the extracted JSON");
            CheckSameFile(data.BinaryPath, output, "the decoded extracted JSON");
            PathUtil.DeleteQuietly(json);
            PathUtil.DeleteQuietly(output);
            return "same bytes as the JSON and day.bin";
        }).ConfigureAwait(false);

        await CheckAsync("7z LZMA decode only (SharpCompress)", () =>
        {
            var decoded = ArchiveReading.DecompressOnly(data.ArchivePath);
            Expect(decoded == new FileInfo(data.JsonPath).Length + new FileInfo(data.ChecksumPath).Length, "the archive decoded to another length than its entries");
            return Task.FromResult<string?>(Megabytes(decoded));
        }).ConfigureAwait(false);
    }

    private async Task CheckCompressedImagesAsync(string work)
    {
        await CheckAsync("GZip image of the binary day file", () => CheckDecompressedAsync(data.GzipPath, static input => new GZipStream(input, CompressionMode.Decompress), work)).ConfigureAwait(false);
#if NET
        if (File.Exists(data.BrotliPath))
            await CheckAsync("Brotli image of the binary day file", () => CheckDecompressedAsync(data.BrotliPath, static input => new BrotliStream(input, CompressionMode.Decompress), work)).ConfigureAwait(false);
        else
            Skip("Brotli image", "prepare ran on .NET Framework");
#else
        Skip("Brotli image", "no BrotliStream on .NET Framework");
#endif
    }

    private Task CheckQueriesAsync(DayFile day, QuerySet queries)
        => CheckAsync("known hits and misses (merge pass over each sorted list)", async () =>
        {
            var activeInActive = new bool[queries.ActiveHits.Length];
            var exemptInExempt = new bool[queries.ExemptHits.Length];
            var exemptInActive = new bool[queries.ExemptHits.Length];
            var missInActive = new bool[queries.Misses.Length];
            var missInExempt = new bool[queries.Misses.Length];
            await DayImages.MarkPresentAsync(day, WhiteListFlatFileList.Active, queries.ActiveHits, activeInActive).ConfigureAwait(false);
            await DayImages.MarkPresentAsync(day, WhiteListFlatFileList.Exempt, queries.ExemptHits, exemptInExempt).ConfigureAwait(false);
            await DayImages.MarkPresentAsync(day, WhiteListFlatFileList.Active, queries.ExemptHits, exemptInActive).ConfigureAwait(false);
            await DayImages.MarkPresentAsync(day, WhiteListFlatFileList.Active, queries.Misses, missInActive).ConfigureAwait(false);
            await DayImages.MarkPresentAsync(day, WhiteListFlatFileList.Exempt, queries.Misses, missInExempt).ConfigureAwait(false);
            Expect(activeInActive.All(static x => x) && exemptInExempt.All(static x => x), "a hit isn't in its list");
            Expect(!exemptInActive.Any(static x => x), "an exempt hit is in the active list too");
            Expect(!missInActive.Any(static x => x) && !missInExempt.Any(static x => x), "a miss is in a list");
            Expect(queries.CandidateGroups > 0, "too few misses for one group of candidates");
            return string.Format(CultureInfo.InvariantCulture, "{0} + {1} hits, {2} misses", queries.ActiveHits.Length, queries.ExemptHits.Length, queries.Misses.Length);
        });

    // The hash reader at several batch and buffer sizes, and the binary day writer in both orders.
    private async Task CheckReaderAndWriterAsync(DayFile day, string work)
    {
        await CheckAsync("hash reader (WhiteListFlatFileHashReader), batches and buffers", async () =>
        {
            var expected = ListSha256(day, WhiteListFlatFileList.Active);
            foreach (var (batch, bufferKiB) in new[] { (1, 64), (64, 64), (4096, 64), (4096, 16), (4096, 256) })
            {
                using var reader = day.OpenReader(WhiteListFlatFileList.Active, bufferKiB * 1024);
                Expect((await ReaderSha256Async(reader, batch).ConfigureAwait(false)).AsSpan().SequenceEqual(expected),
                    string.Format(CultureInfo.InvariantCulture, "batch {0}, buffer {1} KiB read other hashes", batch, bufferKiB));
            }

            return "5 runs, same hashes as the file";
        }).ConfigureAwait(false);

        await CheckAsync("binary day writer (BinaryDayWriter), both orders", async () =>
        {
            var active = day.ReadListBytes(WhiteListFlatFileList.Active);
            var exempt = day.ReadListBytes(WhiteListFlatFileList.Exempt);
            foreach (var exemptFirst in BothOrders)
            {
                var output = Path.Join(work, exemptFirst ? "exempt-first.bin" : "active-first.bin");
                await DayWriting.WriteAsync(output, active, exempt, exemptFirst, 1024, day).ConfigureAwait(false);
                CheckSameFile(data.BinaryPath, output, exemptFirst ? "exempt first" : "active first");
                PathUtil.DeleteQuietly(output);
            }

            return "same bytes as day.bin";
        }).ConfigureAwait(false);
    }

    // The hash struct's members against the file's order, and the two hex decoders.
    private async Task CheckHashAndHexAsync(DayFile day, QuerySet queries)
    {
        await CheckAsync("WhiteListFlatFileHash (CompareTo, Equals, FromBytes, CopyTo)", async () =>
        {
            using var reader = day.OpenReader(WhiteListFlatFileList.Active);
            var hashes = new WhiteListFlatFileHash[Math.Min(100_000, (int)day.ActiveCount)];
            var read = await reader.ReadAsync(hashes).ConfigureAwait(false);
            var bytes = new byte[64];
            for (var i = 1; i < read; i++)
            {
                Expect(hashes[i - 1].CompareTo(hashes[i]) < 0 && hashes[i].CompareTo(hashes[i - 1]) > 0, "CompareTo disagrees with the file's order");
                hashes[i].CopyTo(bytes);
                var copy = WhiteListFlatFileHash.FromBytes(bytes);
                Expect(copy.Equals(hashes[i]) && !copy.Equals(hashes[i - 1]), "Equals is wrong");
                Expect(copy == hashes[i], "CopyTo and FromBytes don't round-trip");
            }

            return read.ToString("N0", CultureInfo.InvariantCulture) + " neighbours";
        }).ConfigureAwait(false);

        await CheckAsync("hex decoders (Convert.FromHexString as the decoder calls it, and the scalar loop)", () =>
        {
            var bytes = new byte[64];
            var library = new byte[64];
            var scalar = new byte[64];
            foreach (var hash in queries.ActiveHits.Concat(queries.Misses))
            {
                hash.CopyTo(bytes);
                var text = Hex.ToUtf8(bytes);
                Expect(Hex.Library(text, library) && library.AsSpan().SequenceEqual(bytes), "the library's hex decoder is wrong");
                Expect(Hex.Scalar(text, scalar) && scalar.AsSpan().SequenceEqual(bytes), "the scalar hex decoder is wrong");
            }

            return Task.FromResult<string?>((queries.ActiveHits.Length + queries.Misses.Length).ToString(CultureInfo.InvariantCulture) + " hashes");
        }).ConfigureAwait(false);
    }

    private Task CheckDownloadAsync(string work)
        => CheckAsync("download (executor and HttpClient copies, local server)", async () =>
        {
            var payloadPath = DownloadPayloadPath(data);
            var expected = Sha256Of(payloadPath);
            using var server = new LocalFileServer(await File.ReadAllBytesAsync(payloadPath).ConfigureAwait(false));
            using var http = new HttpClient();
            var executor = Downloads.CreateExecutor(http, server.BaseAddress);
            foreach (var method in new[] { DownloadMethod.Executor, DownloadMethod.HttpClient16KiB, DownloadMethod.HttpClient80KiB, DownloadMethod.HttpClient256KiB })
            {
                var output = Path.Join(work, "download.bin");
                using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81_920, FileOptions.Asynchronous))
                    await Downloads.DownloadAsync(method, http, executor, server.PayloadAddress, file).ConfigureAwait(false);
                Expect(Sha256Of(output).AsSpan().SequenceEqual(expected), method + " downloaded other bytes");
                PathUtil.DeleteQuietly(output);
            }

            return Path.GetFileName(payloadPath) + ", " + Megabytes(new FileInfo(payloadPath).Length);
        });

    private async Task CheckAsync(string name, Func<Task<string?>> check)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var detail = await check().ConfigureAwait(false);
            await log.WriteLineAsync(string.Format(CultureInfo.InvariantCulture, "PASS  {0} ({1}{2:N1} s)", name, detail is null ? "" : detail + ", ", stopwatch.Elapsed.TotalSeconds)).ConfigureAwait(false);
        }
        catch (VerificationException exception)
        {
            _failures++;
            await log.WriteLineAsync("FAIL  " + name + ": " + exception.Message).ConfigureAwait(false);
        }
    }

    private void Skip(string name, string reason)
    {
        _skipped++;
        log.WriteLine("SKIP  " + name + ": " + reason);
    }

    private async Task<string?> CheckDecompressedAsync(string path, Func<Stream, Stream> decompressor, string work)
    {
        Expect(File.Exists(path), path + " is missing: run prepare again");
        var output = Path.Join(work, "decompressed.bin");
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (var stream = decompressor(input))
        using (var file = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            await stream.CopyToAsync(file, 1 << 20).ConfigureAwait(false);
        CheckSameFile(data.BinaryPath, output, Path.GetFileName(path));
        PathUtil.DeleteQuietly(output);
        return Megabytes(new FileInfo(path).Length) + ", same bytes as day.bin";
    }

    private static byte[] ListSha256(DayFile day, WhiteListFlatFileList list)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(day.ReadListBytes(list));
        return sha.GetHashAndReset();
    }

    private static async Task<byte[]> ReaderSha256Async(WhiteListFlatFileHashReader reader, int batch)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new WhiteListFlatFileHash[batch];
        var bytes = new byte[64];
        int read;
        while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) != 0)
        {
            for (var i = 0; i < read; i++)
            {
                buffer[i].CopyTo(bytes);
                sha.AppendData(bytes);
            }
        }

        return sha.GetHashAndReset();
    }
}
