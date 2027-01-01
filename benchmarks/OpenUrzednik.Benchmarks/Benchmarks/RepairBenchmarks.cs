using System.Globalization;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

using OpenUrzednik.Benchmarks.Columns;
using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Stores;
using OpenUrzednik.Benchmarks.Verification;
using OpenUrzednik.MF.WhiteList.FlatFile;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.Benchmarks.Benchmarks;

/// <summary>The archive format a damaged day is repaired from (#554).</summary>
public enum RepairFormat
{
    /// <summary>The binary day file (<see cref="WhiteListFlatFileBinaryArchiveFormat"/>), the default cold cache.</summary>
    Binary,

    /// <summary>The ministry's <c>.7z</c> (<see cref="WhiteListFlatFileMinistryArchiveFormat"/>).</summary>
    SevenZip,
}

/// <summary>
/// #554: <see cref="WhiteListFlatFileRefresher.RepairAsync"/> of a day with a damaged block, from the disk archive store into the disk
/// store that has the day open, as a lookup leaves it after it found the damage. One repair per iteration: run it with
/// <c>--job short</c> or <c>medium</c>. The repaired day is checked against the known answers after each iteration.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(FlatFileConfig))]
public class RepairBenchmarks : DataBenchmark, IDisposable
{
    private QuerySet? _queries;
    private WhiteListFlatFileDiskArchiveStore? _archives;
    private string _hotDirectory = "";
    private HttpClient? _http;
    private WhiteListFlatFileDiskStore? _hot;
    private WhiteListFlatFileRefresher? _refresher;

    [Params(RepairFormat.Binary, RepairFormat.SevenZip)]
    public RepairFormat Format { get; set; }

    private DateTime Day => Data.Day.ToPublicDate();

    [GlobalSetup]
    public void Setup()
    {
        OpenData();
        DeleteWorkFolders();
        if (Format == RepairFormat.SevenZip && !Data.HasArchive)
            throw new NotSupportedException("The data set has no .7z: put 7-Zip on PATH (or set OUN_BENCH_7Z) and run prepare again.");

        _queries = QuerySet.Load(Data.QueriesPath);
        _archives = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = Path.Join(Work, "cold") });
        using var archive = File.OpenRead(SourcePath(Data, Format));
#pragma warning disable CA2025 // GetResult() blocks until the task has finished, so it doesn't outlive the file.
        _archives.SaveAsync(Day, archive).GetAwaiter().GetResult().EnsureSuccess();
#pragma warning restore CA2025
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        Dispose();
        DeleteWorkFolders();
        CloseData();
    }

    /// <summary>Disposes the store and the <see cref="HttpClient"/> (idempotent); the cleanups call it.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Disposes what the class owns.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        _hot?.Dispose();
        _hot = null;
        _http?.Dispose();
        _http = null;
    }

    [IterationSetup]
    public void BeforeRepair()
    {
        // A day whose first list's first block is damaged, and a lookup that found it: the store has the file open.
        _hotDirectory = Path.Join(Work, "hot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_hotDirectory);
        var path = Path.Join(_hotDirectory, Day.ToString(DayDate.Format, CultureInfo.InvariantCulture) + ".bin");
        File.Copy(Data.BinaryPath, path);
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            file.Position = BinaryDayFormat.HeaderLength;
            var value = file.ReadByte();
            file.Position = BinaryDayFormat.HeaderLength;
            file.WriteByte((byte)(value ^ 0xFF));
        }

        _hot?.Dispose();
        _hot = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = _hotDirectory });
        var found = _hot.FindAsync(Day, [WhiteListFlatFileHash.FromBytes(new byte[WhiteListFlatFileHash.Size])]).GetAwaiter().GetResult();
        Verifier.Expect(found.IsFailure && found.Errors[0] is WhiteListFlatFileBlockDamagedError, "the lookup didn't find the damaged block");

        _http?.Dispose();
        _http = new HttpClient();
        var options = new WhiteListFlatFileOptions { WorkDirectory = Path.Join(Work, "work") };
        IWhiteListFlatFileArchiveFormat format = Format == RepairFormat.SevenZip ? new WhiteListFlatFileMinistryArchiveFormat() : new WhiteListFlatFileBinaryArchiveFormat();
        _refresher = new WhiteListFlatFileRefresher(new WhiteListFlatFileDownloadClient(_http, options), _hot, _archives, format, options: options);
    }

    [Benchmark]
    public async Task Repair()
    {
        var result = await _refresher!.RepairAsync(Day).ConfigureAwait(false);
        Verifier.Expect(result.IsSuccess && result.Value.Source == WhiteListFlatFileRefreshSource.Archive,
            "the repair failed: " + (result.IsFailure ? result.Errors[0].Message : "the day didn't come from the archive store"));
    }

    [IterationCleanup]
    public void AfterRepair()
    {
        using (var store = LibraryStore.Wrap(_hot!, _hotDirectory, Day, DataSet.SizeOf(Data.BinaryPath)))
            Verifier.CheckStore(store, _queries!, "the repaired day");
        Dispose();
    }

    internal static BenchmarkVolume Volume(DataSet data, BenchmarkCase benchmarkCase)
    {
        var size = DataSet.SizeOf(SourcePath(data, Parameter<RepairFormat>(benchmarkCase, nameof(Format))));
        return new BenchmarkVolume(size > 0 ? size : 0, data.Hashes, size > 0 ? size : 0);
    }

    private static string SourcePath(DataSet data, RepairFormat format) => format == RepairFormat.SevenZip ? data.ArchivePath : data.BinaryPath;
}
