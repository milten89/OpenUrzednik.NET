using System.Runtime.CompilerServices;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// Runs the store contract (WhiteListFlatFileStoreContractTest) on the disk store, each store in a temp directory of its own, and adds the
// disk store's own cases: real files, renames, mapped days, damaged files and failing writes.
public sealed partial class WhiteListFlatFileDiskStoreTest : WhiteListFlatFileStoreContractTest
{
    protected override IWhiteListFlatFileStore CreateStore() => CreateDiskStore();

    // A store in a temp directory the fixture disposes.
    private WhiteListFlatFileDiskStore CreateDiskStore()
    {
        var directory = new TempDirectory();
        Disposables.Add(directory);
        return CreateDiskStore(directory);
    }

    // A store in the caller's directory, which the caller may dispose; the fixture disposes it too (a second Dispose does nothing).
    private WhiteListFlatFileDiskStore CreateDiskStore(TempDirectory directory, WhiteListFlatFileDamagedDay damagedDay = WhiteListFlatFileDamagedDay.Keep,
        IOpenUrzednikLogger? logger = null)
    {
        var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath, DamagedDay = damagedDay },
            new OpenUrzednikTelemetry { Logger = logger });
        Disposables.Add(store);
        return store;
    }

    // A store holding the ministry's day, whose file then changes on disk (one byte of the active list) before any lookup maps it.
    private async Task<(WhiteListFlatFileDiskStore Store, TempDirectory Directory, string Path)> DamagedStoreAsync(WhiteListFlatFileDamagedDay damagedDay,
        IOpenUrzednikLogger? logger = null)
    {
        var directory = new TempDirectory();
        Disposables.Add(directory);
        var store = CreateDiskStore(directory, damagedDay, logger);
        (await store.ImportAsync(await MinistryAsync(), Token)).IsSuccess.ShouldBeTrue();
        var path = directory.File("20191121.bin");
        Damage(path);
        return (store, directory, path);
    }

    // Flips the first byte of the active list: the file keeps its length, its header and its date, but not its checksum.
    private static void Damage(string path)
    {
        var bytes = File.ReadAllBytes(path);
        bytes[BinaryDayFormat.HeaderLength] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
    }

    // The store's error for the damaged ministry day: the check's checksum mismatch.
    private static void ShouldBeDamaged<T>(OpenUrzednikResult<T> result)
        => result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileChecksumMismatchError>();

    // Counts the store's full checks of a mapped file.
    private static StrongBox<int> CountChecks(WhiteListFlatFileDiskStore store)
    {
        var checks = new StrongBox<int>();
        var validate = store.Days.Validate;
        store.Days.Validate = (stream, day, token) =>
        {
            Interlocked.Increment(ref checks.Value);
            return validate(stream, day, token);
        };
        return checks;
    }

    // Makes the checks of `day` wait until `gate` completes or the check's own token is cancelled; `started` completes when one waits.
    // Give it sources that run continuations asynchronously: a test resumed inline would block the check it waits for.
    // `ended` completes with whether the check's token was cancelled, after the wait.
    private static void HoldChecks(WhiteListFlatFileDiskStore store, DateTime day, Task gate, TaskCompletionSource<bool> started,
        TaskCompletionSource<bool>? ended = null)
    {
        var validate = store.Days.Validate;
        store.Days.Validate = async (stream, date, token) =>
        {
            if (date.ToPublicDate() == day)
            {
                started.TrySetResult(true);
                await Task.WhenAny(gate, Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, token));
                ended?.TrySetResult(token.IsCancellationRequested);
                token.ThrowIfCancellationRequested();
            }

            return await validate(stream, date, token);
        };
    }

    // How long a test waits for the store's work in the background before it fails: a broken store fails the test instead of hanging it.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // The task's result, or a failed assertion when it doesn't end within `Patience`.
    private static async Task<T> Within<T>(Task<T> task)
    {
        (await Task.WhenAny(task, Task.Delay(Patience, TimeProvider.System, Token)) == task).ShouldBeTrue("the store's work didn't end in time");
        return await task;
    }

    // Waits for a signal from the store's work in the background (a check started or ended). The wait also ends when one of `calls`
    // ends first, and then fails at once: a broken store (a mutant, in mutation testing) never sends the signal, and waiting `Patience`
    // for it in every test would make each run of the tests take far longer.
    private static async Task SignalledAsync(Task signal, params Task[] calls)
    {
        var tasks = new Task[calls.Length + 2];
        tasks[0] = signal;
        calls.CopyTo(tasks, 1);
        tasks[tasks.Length - 1] = Task.Delay(Patience, TimeProvider.System, Token);
        (await Task.WhenAny(tasks)).ShouldBeSameAs(signal, "the store's work ended or stalled before the signal");
    }

    // Whether the condition held within `Patience`. For a state the store reaches without a signal (a disposed flag, the operating
    // system releasing a mapping): it is polled, so the bound is on the real clock.
    private static bool PollUntil(Func<bool> condition)
#pragma warning disable RS0030 // No signal to wait for: the condition is polled, and the real clock bounds the poll.
        => SpinWait.SpinUntil(condition, Patience);
#pragma warning restore RS0030

    // Whether no handle and no mapping of the file is left, without failing: for a wait until a first mapping in the background ends.
    private static bool IsReleased(string path)
    {
        try
        {
            new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        }
        catch (IOException)
        {
            return false;
        }

        return !File.Exists("/proc/self/maps") || !File.ReadAllText("/proc/self/maps").Contains(Path.GetFullPath(path), StringComparison.Ordinal);
    }

    // No file of the directory is mapped any more (Linux lists every mapping; on Windows a deleted file still mapped stays listed).
    private static void ShouldMapNothingIn(TempDirectory directory)
    {
        if (File.Exists("/proc/self/maps"))
            File.ReadAllText("/proc/self/maps").ShouldNotContain(directory.FullPath);
    }

    private async Task<(WhiteListFlatFileDiskStore Store, TempDirectory Directory)> DiskStoreWithAsync(params WhiteListFlatFileDay[] days)
    {
        // The fixture disposes both: they go to the caller.
        var directory = new TempDirectory();
        Disposables.Add(directory);
        var store = CreateDiskStore(directory);
        foreach (var day in days)
            (await store.ImportAsync(day, Token)).IsSuccess.ShouldBeTrue();
        return (store, directory);
    }

    // The ministry's day as the disk store keeps it.
    private async Task<byte[]> StoredMinistryBytesAsync()
    {
        var (_, directory) = await DiskStoreWithAsync(await MinistryAsync());
        return await File.ReadAllBytesAsync(directory.File("20191121.bin"), Token);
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
    private static BinaryDayLayout Layout(string path) => LayoutOf(File.ReadAllBytes(path));

    private static BinaryDayLayout LayoutOf(byte[] file)
    {
        BinaryDayHeader.TryRead(file.AsSpan(0, BinaryDayFormat.HeaderLength), out var read).ShouldBeNull();
        return read.Layout;
    }

    // A file changed after it was written gets a new SHA-256, so the store's check gets past the checksum to the change.
    private static void RewriteChecksum(byte[] file)
    {
        var data = new byte[file.Length - BinaryDayFormat.HeaderLength + BinaryDayFormat.ChecksumOffset];
        Array.Copy(file, BinaryDayFormat.HeaderLength, data, 0, file.Length - BinaryDayFormat.HeaderLength);
        Array.Copy(file, 0, data, file.Length - BinaryDayFormat.HeaderLength, BinaryDayFormat.ChecksumOffset);
        System.Security.Cryptography.SHA256.HashData(data).CopyTo(file, BinaryDayFormat.ChecksumOffset);
    }

    private static void Overwrite(string path, long offset, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = offset;
        file.Write(bytes, 0, bytes.Length);
    }
}
