using System.Diagnostics;
using System.Globalization;
using System.Text;

using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using SharpCompress.Archives.SevenZip;
using SharpCompress.Readers;

namespace OpenUrzednik.Benchmarks.Prepare;

/// <summary>
/// <c>prepare --synthetic [--seed N] [--scale 1.0]</c> or <c>prepare --real [--date yyyy-MM-dd] [--refresh]</c>: builds a data set in
/// the cache folder. The manifest is written last, so a data set without one is incomplete and every command asks to prepare it again.
/// </summary>
internal static class PrepareCommand
{
    internal const string DownloadUrl = "https://wykazpodatnikowvat.mf.gov.pl/plikplaski/";

    internal static async Task<int> RunAsync(CommandOptions options)
    {
        var synthetic = options.Has("--synthetic");
        var real = options.Has("--real");
        if (synthetic == real)
            throw new UsageException("prepare needs exactly one of --synthetic and --real.");

        return synthetic ? await SyntheticAsync(options).ConfigureAwait(false) : await RealAsync(options).ConfigureAwait(false);
    }

    private static async Task<int> SyntheticAsync(CommandOptions options)
    {
        var seed = options.GetInt("--seed", 362);
        var scale = options.GetDouble("--scale", 1.0);
        options.ThrowIfUnknown();
        if (scale > 5)
            throw new UsageException("--scale is at most 5 (one list's bytes must fit one array).");

        var directory = DataSet.DirectoryOf(DataSet.Synthetic);
        Directory.CreateDirectory(directory);
        DataSet.DeleteManifest(directory);
        var dayName = SyntheticDay.Day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var jsonName = dayName + ".json";
        var jsonPath = PathUtil.Join(directory, jsonName);
        Console.WriteLine(FormattableString.Invariant($"Preparing the synthetic day in {directory} (seed {seed}, scale {scale})"));
        var total = Stopwatch.StartNew();

        var stopwatch = Stopwatch.StartNew();
        var sha512 = SyntheticDay.WriteJson(jsonPath, seed, scale, out var activeCount, out var exemptCount);
        await Compat.WriteAllTextAsync(jsonPath + ".sha512sum", SyntheticDay.ChecksumLine(sha512, jsonName), new UTF8Encoding(false)).ConfigureAwait(false);
        Step("JSON", stopwatch, jsonPath);

        var archiveName = dayName + ".7z";
        var sevenZip = SevenZip.Find();
        if (sevenZip is null)
        {
            PathUtil.DeleteQuietly(PathUtil.Join(directory, archiveName));
            Console.WriteLine("  7z archive: skipped, 7-Zip not found (set OUN_BENCH_7Z or put 7z on PATH); the 7z benchmarks will say so");
        }
        else
        {
            stopwatch.Restart();
            SevenZip.Create(sevenZip, directory, archiveName, jsonName, jsonName + ".sha512sum");
            Step("7z archive (" + string.Join(" ", SevenZip.Switches) + ")", stopwatch, PathUtil.Join(directory, archiveName));
        }

        stopwatch.Restart();
        await DayImages.DecodeJsonAsync(jsonPath, DataSet.BinaryPathIn(directory), SyntheticDay.Day).ConfigureAwait(false);
        Step("binary day file (JsonDayDecoder)", stopwatch, DataSet.BinaryPathIn(directory));

        await DayImages.BuildAsync(directory, seed, Console.Out).ConfigureAwait(false);

        DataSet.WriteManifest(directory, new Dictionary<string, string>
        {
            ["date"] = SyntheticDay.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["activeCount"] = activeCount.ToString(CultureInfo.InvariantCulture),
            ["exemptCount"] = exemptCount.ToString(CultureInfo.InvariantCulture),
            ["maskCount"] = SyntheticDay.MaskCount.ToString(CultureInfo.InvariantCulture),
            ["transformationCount"] = SyntheticDay.TransformationCount.ToString(CultureInfo.InvariantCulture),
            ["source"] = "synthetic, seed " + seed.ToString(CultureInfo.InvariantCulture) + ", scale " + scale.ToString(CultureInfo.InvariantCulture),
            ["seed"] = seed.ToString(CultureInfo.InvariantCulture),
            ["preparedOn"] = Environment.Version.ToString(),
        });
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "Done in {0:N1} s. Next: verify.", total.Elapsed.TotalSeconds));
        return 0;
    }

    private static async Task<int> RealAsync(CommandOptions options)
    {
        var dateText = options.Get("--date");
        var refresh = options.Has("--refresh");
        var seed = options.GetInt("--seed", 362);
        options.ThrowIfUnknown();
        var day = dateText is null
            ? WarsawCalendar.Today(TimeProvider.System)
            : DateOnly.ParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dayName = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        var directory = DataSet.DirectoryOf(DataSet.Real);
        Directory.CreateDirectory(directory);
        var existing = TryOpen();
        if (!refresh && existing is not null && existing.Day.Equals(day))
        {
            Console.WriteLine($"The real day {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} is already prepared in {directory}: kept (--refresh downloads it again).");
            return 0;
        }

        DataSet.DeleteManifest(directory);
        var archivePath = PathUtil.Join(directory, dayName + ".7z");
        var url = DownloadUrl + dayName + ".7z";
        var total = Stopwatch.StartNew();
        var stopwatch = Stopwatch.StartNew();
        if (refresh || !File.Exists(archivePath))
        {
            Console.WriteLine($"Downloading {url}");
            await DownloadAsync(url, archivePath).ConfigureAwait(false);
            Step("download", stopwatch, archivePath);
        }
        else
        {
            Console.WriteLine($"Using the archive already downloaded: {archivePath}");
        }

        // The other days' files go, so the folder holds one day.
        foreach (var file in Directory.GetFiles(directory))
        {
            var name = Path.GetFileName(file);
            if (!name.StartsWith(dayName, StringComparison.Ordinal) && name != "manifest.txt")
                PathUtil.DeleteQuietly(file);
        }

        stopwatch.Restart();
        ExtractEntries(archivePath, directory, dayName + ".json");
        Step("JSON and .sha512sum (SharpCompress)", stopwatch, PathUtil.Join(directory, dayName + ".json"));

        stopwatch.Restart();
        var info = await OpenArchiveAsync(archivePath, directory, day).ConfigureAwait(false);
        Step("binary day file (OpenArchiveAsync)", stopwatch, DataSet.BinaryPathIn(directory));

        await DayImages.BuildAsync(directory, seed, Console.Out).ConfigureAwait(false);

        WriteRealManifest(directory, day, info, url, seed);
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "Done in {0:N1} s. Next: verify --data real.", total.Elapsed.TotalSeconds));
        return 0;
    }

    private static void WriteRealManifest(string directory, DateOnly day, WhiteListFlatFileDayInfo info, string url, int seed)
        => DataSet.WriteManifest(directory, new Dictionary<string, string>
        {
            ["date"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["activeCount"] = info.ActiveCount.ToString(CultureInfo.InvariantCulture),
            ["exemptCount"] = info.ExemptCount.ToString(CultureInfo.InvariantCulture),
            ["maskCount"] = info.Masks.Count.ToString(CultureInfo.InvariantCulture),
            ["transformationCount"] = info.TransformationCount.ToString(CultureInfo.InvariantCulture),
            ["source"] = url,
            ["seed"] = seed.ToString(CultureInfo.InvariantCulture),
            ["preparedOn"] = Environment.Version.ToString(),
        });

    private static DataSet? TryOpen()
    {
        try
        {
            return DataSet.Open(DataSet.Real);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // A plain GET of the public file, never through the package (it is what the download benchmark compares against).
    private static async Task DownloadAsync(string url, string path)
    {
        var temporary = path + ".part";
        // No redirects (the file is on the ministry's host only) and no more bytes than the package accepts from an archive.
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        using var response = await http.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                FormattableString.Invariant($"The ministry's server answered {(int)response.StatusCode} {response.ReasonPhrase} for {url}. Today's file may not be published yet, or the day is older than 30 days: try --date."));
        }

        if (response.Content.Headers.ContentLength > FlatFileLimits.MaxArchiveLength)
            throw new InvalidOperationException(FormattableString.Invariant($"{url} is larger than the {FlatFileLimits.MaxArchiveLength:N0} bytes the package accepts for an archive."));

        using (var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var buffer = new byte[1 << 20];
            long total = 0;
            int read;
            while ((read = await body.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > FlatFileLimits.MaxArchiveLength)
                    throw new InvalidOperationException(FormattableString.Invariant($"{url} sent more than the {FlatFileLimits.MaxArchiveLength:N0} bytes the package accepts for an archive."));
                await file.WriteAsync(buffer.AsMemory(0, read), CancellationToken.None).ConfigureAwait(false);
            }
        }

        PathUtil.DeleteQuietly(path);
        File.Move(temporary, path);
    }

    // The two entries the package accepts, under their exact names (nothing else is written, so an entry's name can't leave the folder).
    private static void ExtractEntries(string archivePath, string directory, string jsonName)
    {
        var wanted = new[] { jsonName, jsonName + ".sha512sum" };
        var written = 0;
        using var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var archive = SevenZipArchive.OpenArchive(file, new ReaderOptions { LeaveStreamOpen = true });
        using var reader = archive.ExtractAllEntries();
        while (reader.MoveToNextEntry())
        {
            var key = reader.Entry.Key;
            if (key is null || Array.IndexOf(wanted, key) < 0)
                throw new InvalidOperationException($"The archive holds an unexpected entry: {key}");

            using var entry = reader.OpenEntryStream();
            using var output = new FileStream(PathUtil.Join(directory, key), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
            entry.CopyTo(output, 1 << 20);
            written++;
        }

        if (written != wanted.Length)
            throw new InvalidOperationException("The archive doesn't hold the day's JSON and its .sha512sum.");
    }

    // The package's own path from a kept archive to a checked day file; the day's working file is moved out before the day is disposed.
    private static async Task<WhiteListFlatFileDayInfo> OpenArchiveAsync(string archivePath, string directory, DateOnly day)
    {
        var work = PathUtil.Join(directory, "work", "prepare");
        Directory.CreateDirectory(work);
        PathUtil.EmptyDirectory(work);
        using var http = new HttpClient();
        var client = new WhiteListFlatFileDownloadClient(http, new WhiteListFlatFileOptions { WorkDirectory = work });
        using var archive = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var result = await client.OpenArchiveAsync(day.ToPublicDate(), archive).ConfigureAwait(false);
        if (result.IsFailure)
            throw new InvalidOperationException("The package rejected the archive: " + result.Errors[0].Message);

        using var dayFile = result.Value;
        var produced = Directory.GetFiles(work, "*.bin");
        if (produced.Length != 1)
            throw new InvalidOperationException($"Expected one day file in {work}, found {produced.Length}.");
        var target = DataSet.BinaryPathIn(directory);
        PathUtil.DeleteQuietly(target);
        File.Move(produced[0], target);
        return new WhiteListFlatFileDayInfo(dayFile.Date, dayFile.TransformationCount, dayFile.Masks, dayFile.ActiveCount, dayFile.ExemptCount);
    }

    private static void Step(string name, Stopwatch stopwatch, string path)
        => Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0}: {1:N1} s, {2:N0} bytes", name, stopwatch.Elapsed.TotalSeconds, DataSet.SizeOf(path)));
}
