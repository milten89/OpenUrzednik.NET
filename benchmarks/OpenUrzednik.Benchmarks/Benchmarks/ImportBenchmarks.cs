using System.Diagnostics.CodeAnalysis;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;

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

    /// <summary>The in-memory store: both lists through the package's reader into managed arrays.</summary>
    ManagedArray,

    /// <summary>The SQLite store: a bulk insert of both lists in one transaction, through the package's reader.</summary>
    Sqlite,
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

    [Params(ImportTarget.DiskRename, ImportTarget.DiskCopy, ImportTarget.ManagedArray, ImportTarget.Sqlite)]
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
        if (Target == ImportTarget.DiskCopy && Environment.GetEnvironmentVariable(CopyDirectoryVariable) is { Length: > 0 } copyDirectory)
        {
            Directory.CreateDirectory(copyDirectory);
            _target = Infrastructure.PathUtil.Join(copyDirectory, "oun-bench-" + Guid.NewGuid().ToString("N") + ".bin");
        }

        if (Target == ImportTarget.DiskRename)
        {
            // The working file the download client leaves, on the store's volume.
            _source = NextWorkFile(".bin");
            File.Copy(Data.BinaryPath, _source);
        }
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

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var binary = DataSet.SizeOf(data.BinaryPath);
        var size = Parameter<ImportTarget>(benchmarkCase, nameof(Target)) switch
        {
            ImportTarget.Sqlite => DataSet.SizeOf(data.SqlitePath),
            ImportTarget.ManagedArray => data.ListBytes + (2L * 256 * 1024),
            _ => binary,
        };
        return new BenchmarkVolume(binary, data.Hashes, size);
    }
}
