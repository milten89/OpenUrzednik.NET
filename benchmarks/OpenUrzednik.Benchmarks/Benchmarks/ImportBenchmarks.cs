using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>How a store takes a verified day over (#362, questions 1 and 2).</summary>
public enum ImportTarget
{
    /// <summary>The disk store on the work file's volume: a rename, no copy.</summary>
    DiskRename,

    /// <summary>
    /// The disk store with a copy of the binary day file: into the work folder (the data set's volume) or, with
    /// <c>OUN_BENCH_COPY_DIR</c> set, into that folder, which should be on another volume for a real cross-volume copy.
    /// </summary>
    DiskCopy,

    /// <summary>
    /// <see cref="DiskRename"/> with the flush the package adds before it (#498): a day file just written (in the page cache, as the
    /// writer leaves it) flushed to the disk with <see cref="FileStream.Flush(bool)"/>, then renamed. The difference to
    /// <see cref="DiskRename"/> is what the writer's flush adds to a refresh.
    /// </summary>
    DiskRenameFlushed,

    /// <summary>
    /// <see cref="DiskCopy"/> with the flush the disk store adds after it (#498): the copy, then <see cref="FileStream.Flush(bool)"/> on
    /// it, as the store imports a day another store already took over.
    /// </summary>
    DiskCopyFlushed,

    /// <summary>The in-memory store: both lists through the package's reader into managed arrays.</summary>
    ManagedArray,

    /// <summary>The SQLite store: a bulk insert of both lists in one transaction, through the package's reader.</summary>
    Sqlite,

    /// <summary>
    /// The package's own <see cref="WhiteListFlatFileMemoryStore"/> (#541): <c>ImportAsync</c> of a day the download client's
    /// <c>OpenBinaryAsync</c> opened before the iteration, so only the store's load is timed: both lists into managed arrays, and on
    /// builds with #541 each list's prefix index. Only public API, so the same case runs on builds before #541.
    /// </summary>
    LibraryMemory,
}

/// <summary>
/// Questions 1 and 2: importing a verified binary day file into each store. One import per iteration (seconds each for the copy and
/// SQLite): run it with <c>--job short</c> or <c>medium</c>. Each iteration's result is checked against known hashes after it.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class ImportBenchmarks : DataBenchmark
{
    /// <summary>The folder <see cref="ImportTarget.DiskCopy"/> copies into; unset, the work folder.</summary>
    internal const string CopyDirectoryVariable = "OUN_BENCH_COPY_DIR";

    private DayFile? _day;
    private QuerySet? _queries;
    private string _source = "";
    private string _target = "";
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [IterationCleanup] (AfterImport) disposes it.")]
    private ManagedArrayStore? _loaded;
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP006:Implement IDisposable", Justification = "BenchmarkDotNet's [IterationCleanup] (AfterImport) disposes it.")]
    private WhiteListFlatFileDay? _opened;
    private WhiteListFlatFileMemoryStore? _memoryStore;
    private string _libraryDirectory = "";

    [Params(ImportTarget.DiskRename, ImportTarget.DiskCopy, ImportTarget.DiskRenameFlushed, ImportTarget.DiskCopyFlushed, ImportTarget.ManagedArray, ImportTarget.Sqlite, ImportTarget.LibraryMemory)]
    public ImportTarget Target { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        _day = DayFile.Open(Data.BinaryPath);
        _queries = QuerySet.Load(Data.QueriesPath);
    }

    [GlobalCleanup]
    public void Cleanup() => CloseData();

    [IterationSetup]
    public void BeforeImport()
    {
        _target = NextWorkFile(Target == ImportTarget.Sqlite ? ".sqlite" : ".bin");
        if (Target is ImportTarget.DiskCopy or ImportTarget.DiskCopyFlushed && Environment.GetEnvironmentVariable(CopyDirectoryVariable) is { Length: > 0 } copyDirectory)
        {
            Directory.CreateDirectory(copyDirectory);
            _target = Path.Join(copyDirectory, "oun-bench-" + Guid.NewGuid().ToString("N") + ".bin");
        }

        if (Target is ImportTarget.DiskRename or ImportTarget.DiskRenameFlushed)
        {
            // The working file the download client leaves, on the store's volume.
            _source = NextWorkFile(".bin");
            File.Copy(Data.BinaryPath, _source);
        }

        if (Target == ImportTarget.LibraryMemory)
            OpenLibraryDay();
    }

    [Benchmark]
    public async Task Import()
    {
        switch (Target)
        {
            case ImportTarget.DiskRename:
                File.Move(_source, _target);
                break;
            case ImportTarget.DiskCopy:
                File.Copy(Data.BinaryPath, _target);
                break;
            case ImportTarget.DiskRenameFlushed:
                FlushToDisk(_source);
                File.Move(_source, _target);
                break;
            case ImportTarget.DiskCopyFlushed:
                File.Copy(Data.BinaryPath, _target);
                FlushToDisk(_target);
                break;
            case ImportTarget.LibraryMemory:
                (await _memoryStore!.ImportAsync(_opened!).ConfigureAwait(false)).EnsureSuccess();
                break;
            case ImportTarget.ManagedArray:
#pragma warning disable IDISP003 // AfterImport disposes the store and clears the field after each iteration; a Dispose here would be measured.
                _loaded = await ManagedArrayStore.LoadAsync(Data.BinaryPath).ConfigureAwait(false);
#pragma warning restore IDISP003
                break;
            default:
                await SqliteImage.BuildAsync(_day!, _target).ConfigureAwait(false);
                break;
        }
    }

    [IterationCleanup]
    public void AfterImport()
    {
        var queries = _queries!;
        switch (Target)
        {
            case ImportTarget.ManagedArray:
                Verifier.CheckStore(_loaded!, queries, "the imported in-memory store");
                _loaded!.Dispose();
                _loaded = null;
                break;
            case ImportTarget.LibraryMemory:
                CheckLibraryMemory(queries);
                break;
            case ImportTarget.Sqlite:
                using (var store = new SqliteStore(_target))
                    Verifier.CheckStore(store, queries, "the imported SQLite store");
                break;
            default:
                Verifier.Expect(new FileInfo(_target).Length == new FileInfo(Data.BinaryPath).Length, "the imported day file has another length");
                break;
        }

        Infrastructure.PathUtil.DeleteQuietly(_target);
        Infrastructure.PathUtil.DeleteQuietly(_source);
    }

    // The day the library's memory store imports, opened through the public path as LibraryStore.Load opens it, and an empty store.
    private void OpenLibraryDay()
    {
        _libraryDirectory = Path.Join(Data.WorkDirectory, "library-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_libraryDirectory);

        // OpenBinaryAsync copies the file into the work directory, so the day outlives the file and the client.
        using var httpClient = new HttpClient();
        using var file = File.OpenRead(Data.BinaryPath);
        var client = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = Path.Join(_libraryDirectory, "work") });
        _opened?.Dispose();
#pragma warning disable CA2025 // GetResult() blocks until the task has finished, so it doesn't outlive the file or the client.
        _opened = client.OpenBinaryAsync(Day, file).GetAwaiter().GetResult().EnsureSuccess();
#pragma warning restore CA2025
        _memoryStore = new WhiteListFlatFileMemoryStore();
    }

    // Checks the imported day against the known answers, then frees the store, its folder and the day.
    private void CheckLibraryMemory(QuerySet queries)
    {
        using (var store = LibraryStore.Wrap(_memoryStore!, _libraryDirectory, Day, Data.ListBytes))
            Verifier.CheckStore(store, queries, "the imported library memory store");
        _memoryStore = null;
        _opened!.Dispose();
        _opened = null;
    }

    private DateTime Day => new(Data.Day.Year, Data.Day.Month, Data.Day.Day);

    // What the package does to a finished day file before a store renames it into place (#498).
    private static void FlushToDisk(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None, 1);
        file.Flush(flushToDisk: true);
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var binary = DataSet.SizeOf(data.BinaryPath);
        var size = Parameter<ImportTarget>(benchmarkCase, nameof(Target)) switch
        {
            ImportTarget.Sqlite => DataSet.SizeOf(data.SqlitePath),
            ImportTarget.ManagedArray => data.ListBytes + (2L * 256 * 1024),
            ImportTarget.LibraryMemory => data.ListBytes,
            _ => binary,
        };
        return new BenchmarkVolume(binary, data.Hashes, size);
    }
}
