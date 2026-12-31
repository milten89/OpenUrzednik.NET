using System.Globalization;
using System.Text;

using OpenUrzednik.Benchmarks.Infrastructure;

namespace OpenUrzednik.Benchmarks.Data;

/// <summary>
/// One prepared day in the cache folder (<c>prepare</c>): the ministry's files (<c>yyyyMMdd.json</c>, its <c>.sha512sum</c>,
/// <c>yyyyMMdd.7z</c>), the binary day file the library builds from them (<c>day.bin</c>), the store images (<c>day.sqlite</c>,
/// <c>day.bin.gz</c>, <c>day.bin.br</c>), the known hits and misses (<c>queries.bin</c>) and <c>manifest.txt</c>.
/// </summary>
/// <remarks>
/// The cache folder is <c>--cache</c>, else <c>OUN_BENCH_CACHE</c>, else <c>OpenUrzednik/benchmarks</c> under local application data;
/// the data set is <c>--data</c>, else <c>OUN_BENCH_DATA</c>, else <c>synthetic</c>. Both are environment variables so that
/// BenchmarkDotNet's child processes see them.
/// </remarks>
internal sealed class DataSet
{
    internal const string CacheVariable = "OUN_BENCH_CACHE";
    internal const string DataVariable = "OUN_BENCH_DATA";
    internal const string Synthetic = "synthetic";
    internal const string Real = "real";

    private const string ManifestName = "manifest.txt";

    private DataSet(string name, string directory, Dictionary<string, string> manifest)
    {
        Name = name;
        Directory = directory;
        Day = DateOnly.ParseExact(manifest["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
        ActiveCount = long.Parse(manifest["activeCount"], CultureInfo.InvariantCulture);
        ExemptCount = long.Parse(manifest["exemptCount"], CultureInfo.InvariantCulture);
        MaskCount = int.Parse(manifest["maskCount"], CultureInfo.InvariantCulture);
        TransformationCount = int.Parse(manifest["transformationCount"], CultureInfo.InvariantCulture);
        Source = manifest.TryGetValue("source", out var source) ? source : name;
        Manifest = manifest;
    }

    internal string Name { get; }

    internal string Directory { get; }

    internal DateOnly Day { get; }

    internal long ActiveCount { get; }

    internal long ExemptCount { get; }

    internal int MaskCount { get; }

    internal int TransformationCount { get; }

    /// <summary>Where the day came from: the generator's seed and scale, or the ministry's URL.</summary>
    internal string Source { get; }

    internal IReadOnlyDictionary<string, string> Manifest { get; }

    internal string DayName => Day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    internal string JsonPath => Path.Join(Directory, DayName + ".json");

    internal string ChecksumPath => JsonPath + ".sha512sum";

    internal string ArchivePath => Path.Join(Directory, DayName + ".7z");

    internal string BinaryPath => BinaryPathIn(Directory);

    internal string SqlitePath => Path.Join(Directory, "day.sqlite");

    internal string GzipPath => Path.Join(Directory, "day.bin.gz");

    internal string BrotliPath => Path.Join(Directory, "day.bin.br");

    internal string QueriesPath => QueriesPathIn(Directory);

    /// <summary>The scratch folder of benchmarks and scenarios, on the same volume as the data (a rename stays a rename).</summary>
    internal string WorkDirectory => Path.Join(Directory, "work");

    /// <summary>How a library store's folder under <see cref="WorkDirectory"/> starts (<c>LibraryStore</c>).</summary>
    internal const string LibraryStoreFolderPrefix = "library-";

    internal bool HasArchive => File.Exists(ArchivePath);

    internal long ListBytes => (ActiveCount + ExemptCount) * 64;

    internal long Hashes => ActiveCount + ExemptCount;

    internal static string CacheRoot
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable(CacheVariable);
            if (!string.IsNullOrWhiteSpace(configured))
                return Path.GetFullPath(configured);

            return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenUrzednik", "benchmarks");
        }
    }

    internal static string CurrentName
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable(DataVariable);
            return string.IsNullOrWhiteSpace(configured) ? Synthetic : configured!.Trim();
        }
    }

    internal static string DirectoryOf(string name) => Path.Join(CacheRoot, name);

    internal static string BinaryPathIn(string directory) => Path.Join(directory, "day.bin");

    internal static string QueriesPathIn(string directory) => Path.Join(directory, "queries.bin");

    /// <summary>Applies <c>--cache</c> and <c>--data</c> to this process and the processes it starts.</summary>
    internal static void ApplyOptions(CommandOptions options)
    {
        var cache = options.Get("--cache");
        if (cache is not null)
            Environment.SetEnvironmentVariable(CacheVariable, Path.GetFullPath(cache));

        var data = options.Get("--data");
        if (data is not null)
        {
            if (data != Synthetic && data != Real)
                throw new UsageException($"--data is '{Synthetic}' or '{Real}', not '{data}'.");
            Environment.SetEnvironmentVariable(DataVariable, data);
        }
    }

    /// <summary>The data set named by the environment; fails with what to run when it isn't prepared.</summary>
    internal static DataSet OpenCurrent() => Open(CurrentName);

    internal static DataSet Open(string name)
    {
        var directory = DirectoryOf(name);
        var manifest = Path.Join(directory, ManifestName);
        if (!File.Exists(manifest))
        {
            throw new InvalidOperationException(
                $"The {name} data set isn't prepared in {directory}. Run `prepare --{name}` first (see benchmarks/README.md).");
        }

        return new DataSet(name, directory, ReadManifest(manifest));
    }

    /// <summary>The data set named by the environment, or null when it isn't prepared (the summary's columns then show '?').</summary>
    internal static DataSet? TryOpenCurrent()
    {
        try
        {
            return OpenCurrent();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    internal static void WriteManifest(string directory, IEnumerable<KeyValuePair<string, string>> values)
    {
        var text = new StringBuilder();
        foreach (var pair in values)
            text.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');
        File.WriteAllText(Path.Join(directory, ManifestName), text.ToString(), new UTF8Encoding(false));
    }

    internal static void DeleteManifest(string directory) => PathUtil.DeleteQuietly(Path.Join(directory, ManifestName));

    internal static long SizeOf(string path) => File.Exists(path) ? new FileInfo(path).Length : -1;

    /// <summary>Creates a folder under the work folder, emptied of what an earlier run left.</summary>
    internal string PrepareWorkDirectory(string subfolder)
    {
        var directory = Path.Join(WorkDirectory, subfolder);
        System.IO.Directory.CreateDirectory(directory);
        PathUtil.EmptyDirectory(directory);
        return directory;
    }

    /// <summary>
    /// Deletes the folders under the work folder whose names start with one of <paramref name="prefixes"/>: those a killed process left
    /// (a library store's <c>library-…</c>, the comparison's <c>memory-…</c>). Call it before a run starts its processes, never while
    /// another run uses the data set. A folder still in use stays and is reported.
    /// </summary>
    internal void DeleteLeftoverWorkFolders(params string[] prefixes)
    {
        if (!System.IO.Directory.Exists(WorkDirectory))
            return;

        foreach (var directory in System.IO.Directory.GetDirectories(WorkDirectory))
        {
            var name = Path.GetFileName(directory);
            if (!prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
                continue;
            try
            {
                System.IO.Directory.Delete(directory, recursive: true);
            }
            catch (IOException exception)
            {
                Console.WriteLine("// Left " + directory + ": " + exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                Console.WriteLine("// Left " + directory + ": " + exception.Message);
            }
        }
    }

    internal string Describe()
        => string.Format(CultureInfo.InvariantCulture, "{0} day {1:yyyy-MM-dd}: {2:N0} active, {3:N0} exempt, {4:N0} masks, {5:N0} rounds ({6})",
            Name, Day, ActiveCount, ExemptCount, MaskCount, TransformationCount, Source);

    private static Dictionary<string, string> ReadManifest(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(path))
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
                values[line.Substring(0, separator)] = line.Substring(separator + 1);
        }

        foreach (var key in new[] { "date", "activeCount", "exemptCount", "maskCount", "transformationCount" })
        {
            if (!values.ContainsKey(key))
                throw new InvalidOperationException($"{path} has no '{key}': run prepare again.");
        }

        return values;
    }
}
