using System.Collections.Concurrent;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The days of <see cref="WhiteListFlatFileDiskStore"/> in one directory (ADR-0027): the day files <c>yyyyMMdd.bin</c>, the hidden files of
/// imports (<c>.import-…</c>) and deleted days (<c>.deleted-…</c>), the leases of the mapped days and the lock of the writes. The public
/// class checks the arguments and forwards here.
/// </summary>
internal sealed class DayDirectory(string directory) : IDisposable
{
    private const string DayExtension = ".bin";
    private const string ImportPrefix = ".import-";
    private const string TombstonePrefix = ".deleted-";

    // "yyyyMMdd.bin"
    private const int DayNameLength = 12;

    private readonly SemaphoreSlim _writes = new(1, 1);
    private readonly ConcurrentDictionary<int, DayLease> _leases = new();
    private readonly object _opening = new();
    private int _disposed;

    /// <summary>The directory of the days.</summary>
    internal string Directory { get; } = directory;

    /// <summary>Deletes a file; tests replace it to refuse a delete on any operating system.</summary>
    internal Action<string> DeleteFile { get; set; } = File.Delete;

    /// <summary>
    /// Moves a file (source, destination, overwrite), the day's working file included; tests replace it to make a rename fail on any
    /// operating system.
    /// </summary>
    internal Action<string, string, bool> MoveFile { get; set; } = static (source, destination, overwrite) => File.Move(source, destination, overwrite);

    /// <summary>Runs after a lookup mapped a day, before it stores the day's lease; tests make it wait there.</summary>
    internal Action? AfterMapping { get; set; }

    /// <summary>The lock of the writes (imports, lists and deletes); tests hold it to make a write wait.</summary>
    internal SemaphoreSlim Writes => _writes;

    /// <summary>The info of a stored day; the file must still be there (another process may have deleted or replaced it).</summary>
    internal OpenUrzednikResult<WhiteListFlatFileDayInfo> GetDay(DateOnly day)
    {
        ThrowIfDisposed();
        var acquired = Acquire(day, verify: true);
        if (acquired.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(acquired.Errors);

        var lease = acquired.Value;
        var info = lease.Lookup.Info;
        lease.Release();
        return OpenUrzednikResult.Success(info);
    }

    /// <summary>Looks the candidates up in a stored day, on its cached mapping when there is one.</summary>
    internal OpenUrzednikResult<WhiteListFlatFileMatch> Find(DateOnly day, IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        ThrowIfDisposed();
        var acquired = Acquire(day, verify: false);
        if (acquired.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(acquired.Errors);

        var lease = acquired.Value;
        try
        {
            return lease.Lookup.Find(hashes);
        }
        finally
        {
            lease.Release();
        }
    }

    /// <summary>
    /// Unmaps the days (a lookup that is running finishes first; one that is mapping a day unmaps it and throws
    /// <see cref="ObjectDisposedException"/>). Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            // Under the lock of the mappings: a lookup mapping a day now sees the flag before it stores the lease, or stored it before.
            lock (_opening)
            {
                foreach (var lease in _leases)
                    Retire(lease.Key, lease.Value);
            }
        }

        // The semaphore isn't disposed: a write still running releases it when it ends. Without a wait handle it holds nothing to free.
    }

    /// <summary>The default directory of the days under <paramref name="localApplicationData"/>.</summary>
    internal static string DefaultDirectory(string localApplicationData)
        => localApplicationData + Path.DirectorySeparatorChar + "OpenUrzednik" + Path.DirectorySeparatorChar + "MF.WhiteList.FlatFile"
            + Path.DirectorySeparatorChar + "hot";

    /// <summary>The day a file name <c>yyyyMMdd.bin</c> holds.</summary>
    internal static bool TryParseDayName(string name, out DateOnly day)
    {
        day = default;
        if (name.Length != DayNameLength || !name.EndsWith(DayExtension, StringComparison.Ordinal))
            return false;

        var number = 0;
        for (var i = 0; i < DayNameLength - DayExtension.Length; i++)
        {
            var digit = name[i] - '0';
            if (digit < 0 || digit > 9)
                return false;
            number = (number * 10) + digit;
        }

        return DayDate.TryFromNumber(number, out day);
    }

    internal async Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var date = DateOnly.FromDateTime(day.Date);
            System.IO.Directory.CreateDirectory(Directory);
            var target = DayPath(date);
            var temporary = HiddenPath(ImportPrefix);
            var original = day.CurrentPath;
            string? tombstone;
            try
            {
                if (!day.TryMoveTo(temporary, Rename))
                    File.Copy(original, temporary);
                tombstone = Replace(temporary, target);
            }
            catch (IOException)
            {
                UndoImport(day, temporary, original);
                throw;
            }
            catch (UnauthorizedAccessException)
            {
                UndoImport(day, temporary, original);
                throw;
            }

            if (Moved(day, temporary))
                day.Release(target);
            RetireLease(date.DayNumber);
            if (tombstone is not null)
                TryDelete(tombstone);
            return OpenUrzednikResult.Success();
        }
        finally
        {
            _writes.Release();
        }
    }

    internal async Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Sorted whatever order the file system lists the files in (NTFS sorts names, ext4 doesn't).
            var days = new SortedSet<DateTime>();
            DateOnly day;
            if (System.IO.Directory.Exists(Directory))
            {
                foreach (var path in System.IO.Directory.EnumerateFiles(Directory))
                {
                    var name = Path.GetFileName(path);
                    if (name.StartsWith(TombstonePrefix, StringComparison.Ordinal) && name.EndsWith(DayExtension, StringComparison.Ordinal))
                        TryDelete(path);
                    else if (TryParseDayName(name, out day))
                        days.Add(day.ToPublicDate());
                }
            }

            return OpenUrzednikResult.Success<IReadOnlyList<DateTime>>(new List<DateTime>(days));
        }
        finally
        {
            _writes.Release();
        }
    }

    internal async Task<OpenUrzednikResult> DeleteDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var tombstone = HiddenPath(TombstonePrefix);
            try
            {
                Rename(DayPath(day), tombstone);
            }
            catch (IOException exception) when (IsNotFound(exception))
            {
                RetireLease(day.DayNumber);
                return NotFoundError(day);
            }

            RetireLease(day.DayNumber);
            TryDelete(tombstone);
            return OpenUrzednikResult.Success();
        }
        finally
        {
            _writes.Release();
        }
    }

    // A lease of the day's mapping for one lookup: the cached one, or a new mapping. With `verify`, the file must still be there and be
    // the one the cached lease maps (another process may have deleted or replaced it).
    private OpenUrzednikResult<DayLease> Acquire(DateOnly day, bool verify)
    {
        var number = day.DayNumber;
        DayLease? lease;
        if (verify)
        {
            var file = new FileInfo(DayPath(day));
            if (!file.Exists)
            {
                RetireLease(number);
                return NotFound(day);
            }

            if (_leases.TryGetValue(number, out lease) && !lease.Maps(file))
                Retire(number, lease);
        }

        if (_leases.TryGetValue(number, out lease) && lease.TryAcquire())
            return new OpenUrzednikResult<DayLease>(lease);

        lock (_opening)
        {
            // Another lookup may have mapped the day meanwhile.
            if (_leases.TryGetValue(number, out lease) && lease.TryAcquire())
                return new OpenUrzednikResult<DayLease>(lease);

            OpenUrzednikResult<MappedDayLookup> opened;
            try
            {
                opened = MappedDayLookup.Open(DayPath(day), day);
            }
            catch (IOException exception) when (IsNotFound(exception))
            {
                return NotFound(day);
            }

            if (opened.IsFailure)
                return OpenUrzednikResult.Failure<DayLease>(opened.Errors);

            var lookup = opened.Value;
            AfterMapping?.Invoke();
            if (IsDisposed)
            {
                lookup.Dispose();
                throw new ObjectDisposedException(nameof(WhiteListFlatFileDiskStore));
            }

            lease = new DayLease(lookup, lookup.FileLength, lookup.LastWriteTimeUtc);
            lease.TryAcquire();
            _leases[number] = lease;
            return new OpenUrzednikResult<DayLease>(lease);
        }
    }

    // Retires the day's lease under the lock of the mappings: a lookup that mapped the old file before a delete or import renamed it
    // stores its lease before this runs, so it is retired too, never left to answer from a day that is gone.
    private void RetireLease(int number)
    {
        lock (_opening)
        {
            DayLease? lease;
            if (_leases.TryGetValue(number, out lease))
                Retire(number, lease);
        }
    }

    // Removes this lease (not a newer one of the same day) and gives the store's reference back.
    private void Retire(int number, DayLease lease)
    {
        // Stryker disable once Statement : equivalent, a retired lease left in the map can't be acquired (DayLease.TryAcquire refuses it), so the next lookup maps the day again and overwrites the entry; removing it only frees the entry early
        ((ICollection<KeyValuePair<int, DayLease>>)_leases).Remove(new KeyValuePair<int, DayLease>(number, lease));
        lease.Retire();
    }

    // Moves the new file over the stored one; on Windows a mapped file can't be replaced, so it is renamed away first.
    // Returns the hidden name of the old file to delete, or null.
    private string? Replace(string temporary, string target)
    {
        if (TryReplace(temporary, target))
            return null;

        var tombstone = HiddenPath(TombstonePrefix);
        Rename(target, tombstone);
        try
        {
            Rename(temporary, target);
        }
        catch (IOException)
        {
            // Back where it was, unless another process stored the day meanwhile: its file stays.
            RenameQuietly(tombstone, target);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            RenameQuietly(tombstone, target);
            throw;
        }

        return tombstone;
    }

    // A failed import leaves no file of its own: the day's file goes back where it was (or the copy is deleted).
    private void UndoImport(WhiteListFlatFileDay day, string temporary, string original)
    {
        if (Moved(day, temporary) && TryMoveBack(day, original))
            return;

        TryDelete(temporary);
    }

    // Whether the day's own file was moved to `temporary` (not copied).
    private static bool Moved(WhiteListFlatFileDay day, string temporary) => string.Equals(day.CurrentPath, temporary, StringComparison.Ordinal);

    private static bool IsNotFound(IOException exception) => exception is FileNotFoundException or DirectoryNotFoundException;

    private bool TryMoveBack(WhiteListFlatFileDay day, string original)
    {
        try
        {
            return day.TryMoveTo(original, Rename);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Renames a file; an existing destination fails it.
    private void Rename(string source, string destination) => MoveFile(source, destination, false);

    // Renames a file over an existing one; false when the system refuses (Windows, while the destination is mapped).
    private bool TryReplace(string source, string destination)
    {
        try
        {
            MoveFile(source, destination, true);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Renames a file back after a failure; if that fails too, it stays where it is (a later list deletes a deleted day's hidden file).
    private void RenameQuietly(string source, string destination)
    {
        try
        {
            Rename(source, destination);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // A file that can't be deleted now (another process maps it) is left: a later list deletes a deleted day's hidden file.
    private void TryDelete(string path)
    {
        try
        {
            DeleteFile(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private string DayPath(DateOnly day)
        => Directory + Path.DirectorySeparatorChar + day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + DayExtension;

    private string HiddenPath(string prefix)
        => Directory + Path.DirectorySeparatorChar + prefix + Guid.NewGuid().ToString() + DayExtension;

    private static OpenUrzednikResult<DayLease> NotFound(DateOnly day) => new(NotFoundError(day));

    private static WhiteListFlatFileDayNotFoundError NotFoundError(DateOnly day)
        => new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the flat file of the requested day.", day.ToPublicDate());

    /// <summary>Whether the store was disposed.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    internal void ThrowIfDisposed()
    {
        if (IsDisposed)
            throw new ObjectDisposedException(nameof(WhiteListFlatFileDiskStore));
    }
}
