using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Runs the store contract (WhiteListFlatFileStoreContractTest) on the disk store, each store in a temp directory of its own, and adds the
// disk store's own cases: real files, renames, mapped days, damaged files and failing writes.
public sealed partial class WhiteListFlatFileDiskStoreTest : WhiteListFlatFileStoreContractTest
{
    protected override IWhiteListFlatFileStore CreateStore() => CreateDiskStore(out _);

    private WhiteListFlatFileDiskStore CreateDiskStore(out TempDirectory directory)
    {
        directory = new TempDirectory();
        Disposables.Add(directory);
        var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath });
        Disposables.Add(store);
        return store;
    }

    private async Task<(WhiteListFlatFileDiskStore Store, TempDirectory Directory)> DiskStoreWithAsync(params WhiteListFlatFileDay[] days)
    {
        var store = CreateDiskStore(out var directory);
        foreach (var day in days)
            (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        return (store, directory);
    }

    // The ministry's day as the disk store keeps it.
    private async Task<byte[]> StoredMinistryBytesAsync()
    {
        var (_, directory) = await DiskStoreWithAsync(await MinistryAsync());
        return File.ReadAllBytes(directory.File("20191121.bin"));
    }

    // Makes the store's renames for which `fails` (source, destination) is true throw `failure`; the others go through.
    private static void FailMoves(WhiteListFlatFileDiskStore store, Func<string, string, bool> fails, Func<Exception> failure)
    {
        var move = store.Days.MoveFile;
        store.Days.MoveFile = (source, destination, overwrite) =>
        {
            if (fails(source, destination))
                throw failure();
            move(source, destination, overwrite);
        };
    }

    // The import's hidden file renamed to the stored day's name.
    private static bool ImportToDay(string source, string destination)
        => Path.GetFileName(source).StartsWith(".import-", StringComparison.Ordinal) && Path.GetFileName(destination).Length == 12;

    // Records the files the store deletes.
    private static List<string> RecordDeletes(WhiteListFlatFileDiskStore store)
    {
        var deleted = new List<string>();
        var delete = store.Days.DeleteFile;
        store.Days.DeleteFile = path =>
        {
            deleted.Add(Path.GetFileName(path));
            delete(path);
        };
        return deleted;
    }

    private static string[] Names(TempDirectory directory) => directory.Files().Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray()!;

    // The layout of a stored day file, read from its header.
    private static BinaryDayLayout Layout(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(0, BinaryDayFormat.HeaderLength);
        BinaryDayHeader.TryRead(header, out var read).ShouldBeNull();
        return read.Layout;
    }

    private static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }
}
