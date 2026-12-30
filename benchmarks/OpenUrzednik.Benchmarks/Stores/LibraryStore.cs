using OpenUrzednik.Benchmarks.Data;
using OpenUrzednik.Benchmarks.Infrastructure;
using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// The library's own hot stores (#322) behind the prototypes' interface: <see cref="WhiteListFlatFileDiskStore"/> and
/// <see cref="WhiteListFlatFileMemoryStore"/>, each with the data set's day imported through the public path (the download client's
/// <c>OpenBinaryAsync</c>, then <c>ImportAsync</c>). A lookup goes through <see cref="IWhiteListFlatFileStore.FindAsync"/>, as the
/// verifier's does, so it includes the task and the result.
/// </summary>
internal sealed class LibraryStore : IHashStore
{
    private readonly IWhiteListFlatFileStore _store;
    private readonly string _directory;
    private readonly WhiteListFlatFileHash[] _one = new WhiteListFlatFileHash[1];

    private LibraryStore(IWhiteListFlatFileStore store, string directory, DateTime day, long sizeInBytes)
    {
        _store = store;
        _directory = directory;
        Day = day;
        SizeInBytes = sizeInBytes;
    }

    /// <summary>The library's store, for the verifier's benchmarks.</summary>
    internal IWhiteListFlatFileStore Store => _store;

    /// <summary>The day the store holds.</summary>
    internal DateTime Day { get; }

    public long SizeInBytes { get; }

    /// <summary>Imports <paramref name="data"/>'s day into a new store of <paramref name="kind"/> (<see cref="StoreKind.LibraryDisk"/>,
    /// <see cref="StoreKind.LibraryDiskRandomAccess"/> or <see cref="StoreKind.LibraryMemory"/>) in a folder of its own under the data set's
    /// work folder.</summary>
    internal static LibraryStore Load(StoreKind kind, DataSet data)
    {
        var directory = Path.Join(data.WorkDirectory, DataSet.LibraryStoreFolderPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var day = new DateTime(data.Day.Year, data.Day.Month, data.Day.Day);
        var onDisk = kind != StoreKind.LibraryMemory;
        IWhiteListFlatFileStore store = onDisk
            ? new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions
            {
                Directory = Path.Join(directory, "hot"),
                ReadMethod = kind == StoreKind.LibraryDiskRandomAccess ? WhiteListFlatFileReadMethod.RandomAccess : WhiteListFlatFileReadMethod.MemoryMapped,
            })
            : new WhiteListFlatFileMemoryStore();
        using (var httpClient = new HttpClient())
        using (var file = File.OpenRead(data.BinaryPath))
        {
            var client = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = Path.Join(directory, "work") });
#pragma warning disable CA2025 // GetResult() blocks until each task has finished, so none outlives the file or the opened day; the analyzer only knows await.
            using var opened = client.OpenBinaryAsync(day, file).GetAwaiter().GetResult().EnsureSuccess();
            store.ImportAsync(opened).GetAwaiter().GetResult().EnsureSuccess();
#pragma warning restore CA2025
        }

        var size = onDisk ? DataSet.SizeOf(data.BinaryPath) : data.ListBytes;
        return new LibraryStore(store, directory, day, size);
    }

    /// <summary>
    /// Wraps a library store that already holds <paramref name="day"/>, for the verifier's checks; it takes over the store and the folder
    /// <paramref name="directory"/>, which its <see cref="Dispose"/> deletes.
    /// </summary>
    internal static LibraryStore Wrap(IWhiteListFlatFileStore store, string directory, DateTime day, long sizeInBytes)
        => new(store, directory, day, sizeInBytes);

    public WhiteListFlatFileList Find(in WhiteListFlatFileHash hash)
    {
        _one[0] = hash;
        return _store.FindAsync(Day, _one).GetAwaiter().GetResult().EnsureSuccess().List;
    }

    public int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list)
    {
        var match = _store.FindAsync(Day, candidates.ToArray()).GetAwaiter().GetResult().EnsureSuccess();
        list = match.List;
        return match.List == WhiteListFlatFileList.None ? -1 : match.CandidateIndex;
    }

    public void Dispose()
    {
        (_store as IDisposable)?.Dispose();
        PathUtil.EmptyDirectory(_directory);
        Directory.Delete(_directory, recursive: true);
    }
}
