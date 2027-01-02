using System.Collections.Concurrent;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The days of <see cref="WhiteListFlatFileDiskStore"/> in one directory (ADR-0027): the day files <c>yyyyMMdd.bin</c>, the hidden files of
/// imports (<c>.import-…</c>), deleted days (<c>.deleted-…</c>) and quarantined days (<c>.damaged-…</c>), the leases of the mapped days,
/// the first mappings in progress and the lock of the writes. The public class checks the arguments and forwards here.
/// </summary>
/// <remarks>
/// The first lookup of a day in the process opens its file with the store's read method (<see cref="WhiteListFlatFileReadMethod"/>: it maps
/// the file or reads it with file reads) and checks its header and block table (<see cref="FileDayLookup"/>, #506) on
/// the thread pool, outside the lock of the mappings: concurrent lookups of the day wait for that one opening, lookups of other days
/// don't wait at all. Then each lookup checks the blocks it reads the first time it reads them. A table that the header's checksum doesn't
/// cover fails the opening, as any damaged header does; no check of the whole file is the fallback. A damaged file is
/// handled as <see cref="WhiteListFlatFileDamagedDay"/> says; a damaged block, or a prefix index that doesn't fit its list (#560), found
/// by a lookup fails only the lookups that read it with <see cref="WhiteListFlatFileDamagedDay.Keep"/>, and removes or quarantines the day
/// with the other values.
/// </remarks>
/// <param name="directory">The directory of the days.</param>
/// <param name="damagedDay">What to do with a stored file that fails its check, or whose prefix index a lookup finds not to fit its
/// list.</param>
/// <param name="logger">The logger of the damaged files.</param>
/// <param name="readMethod">How the lookups read a day file (a defined value).</param>
internal sealed partial class DayDirectory(string directory, WhiteListFlatFileDamagedDay damagedDay, IOpenUrzednikLogger logger,
    WhiteListFlatFileReadMethod readMethod = WhiteListFlatFileReadMethod.MemoryMapped) : IDisposable
{
    private const string DayExtension = BinaryDayFormat.FileExtension;
    private const string ImportPrefix = ".import-";
    private const string TombstonePrefix = ".deleted-";
    private const string DamagedPrefix = ".damaged-";
    private const string DayNameFormat = DayDate.Format;

    // "yyyyMMdd.bin"
    private const int DayNameLength = DayDate.Length + 4;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "SemaphoreSlim.Dispose isn't thread-safe and must run only after every other call on it has ended: a write still running when the directory is disposed releases it later. Without AvailableWaitHandle it holds no unmanaged resource, so the garbage collector frees it.")]
    private readonly SemaphoreSlim _writes = new(1, 1);
    private readonly ConcurrentDictionary<int, DayLease> _leases = new();

    // The first mappings in progress, at most one per day; only under the lock of the mappings.
    private readonly Dictionary<int, DayOpening> _openings = [];

    // The damaged files the store checked, by day: kept where they are (WhiteListFlatFileDamagedDay.Keep), or whose removal or
    // quarantine failed or is in progress; an import, a replace or a delete of the day forgets its entry.
    private readonly ConcurrentDictionary<int, DamagedFile> _damaged = new();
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

    /// <summary>
    /// Opens the store's copy of a day for writing, so the import can flush it to the disk; tests replace it to record the flush.
    /// </summary>
    internal Func<string, FileStream> OpenCopy { get; set; } = static path => new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None, 1);

    /// <summary>
    /// Runs after a first mapping of a day opened its file, also when the file failed its checks, before the opening stores the day's
    /// lease or handles the damaged file, with the day and the mapping's token; tests count the openings or make one wait there.
    /// </summary>
    internal Func<DateOnly, CancellationToken, Task>? AfterMapping { get; set; }

    /// <summary>
    /// Called with a damaged day the store keeps and its error, right after the damage is logged: a failed opening, a prefix index that
    /// doesn't fit its list (once per opened file) or a damaged block (once per block and opened file). Its exception fails that lookup.
    /// </summary>
    internal Action<DateOnly, OpenUrzednikError>? Damaged { get; set; }

    /// <summary>The lock of the writes (imports, replaces, lists and deletes); tests hold it to make a write wait.</summary>
    internal SemaphoreSlim Writes => _writes;

    /// <summary>
    /// The info of a stored day; the file must still be there (another process may have deleted or replaced it). Completes at once when
    /// the day is mapped already.
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var number = day.DayNumber;

        // The file is checked on every call, so a day another process deleted or replaced is noticed here (ADR-0027). A mapped day's
        // lease has the file's path, so that check builds no path (#630); the lease is read first, so the check is never older than it.
        DayLease? lease;
        if (!_leases.TryGetValue(number, out lease))
            return GetUnmappedDayAsync(day, cancellationToken);

        var file = new FileInfo(lease.Path);
        if (!file.Exists)
            return Missing(day);

        // The cached mapping of the same file answers here, without an async method's state machine (performance.md) or a task of the
        // call's own (DayLookup.CompletedInfo, #631).
        if (!lease.Maps(file))
        {
            Retire(number, lease);
        }
        else if (lease.TryAcquire())
        {
            lease.Release();
            return lease.Lookup.CompletedInfo;
        }

        return GetDayCoreAsync(day, cancellationToken);
    }

    /// <summary>Looks the candidates up in a stored day, on its cached mapping when there is one (then it completes at once).</summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateOnly day, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        // The cached mapping answers here, without an async method's state machine (performance.md).
        DayLease? lease;
        if (_leases.TryGetValue(day.DayNumber, out lease) && lease.TryAcquire())
            return Find(day, lease, hashes, cancellationToken);

        return FindCoreAsync(day, hashes, cancellationToken);
    }

    /// <summary>
    /// Unmaps the days (a lookup that is running finishes first; a first mapping in progress unmaps its day when its check ends, and its
    /// lookups throw <see cref="ObjectDisposedException"/>, also when the file is damaged or gone: a damaged file is then left as it is).
    /// Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            // Under the lock of the mappings: a first mapping now sees the flag before it stores the lease, or stored it before.
            lock (_opening)
            {
                foreach (var lease in _leases)
                    Retire(lease.Key, lease.Value);
            }
        }

        // The semaphore isn't disposed: a write still running releases it when it ends. Without a wait handle it holds nothing to free.
    }

    /// <summary>The default directory of the days under <paramref name="localApplicationData"/>.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="localApplicationData"/> is empty: the machine has no such folder.</exception>
    internal static string DefaultDirectory(string localApplicationData)
        => localApplicationData.Length == 0
            ? throw new InvalidOperationException(
                "The local application data folder isn't known on this machine; set WhiteListFlatFileDiskStoreOptions.Directory.")
            : Path.Join(localApplicationData, "OpenUrzednik", "MF.WhiteList.FlatFile", "hot");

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
            day.ThrowIfDisposed();
            var date = DateOnly.FromDateTime(day.Date);
            System.IO.Directory.CreateDirectory(Directory);
            var target = DayPath(date);

            // A day the store has stays: the ministry publishes one file per day, so a second import is the same day again. A damage
            // kept for the day is forgotten: a good copy restored with the damaged file's length and last write time is checked again.
            if (File.Exists(target))
            {
                ForgetDamage(date.DayNumber);
                return OpenUrzednikResult.Success();
            }

            var refusal = Refusal(day);
            if (refusal is not null)
                return OpenUrzednikResult.Failure(refusal);

            var temporary = HiddenPath(ImportPrefix);
            var original = day.CurrentPath;
            try
            {
                MoveOrCopy(day, original, temporary);
                Rename(temporary, target);
            }
            catch (IOException) when (File.Exists(target))
            {
                // Another process stored the day meanwhile: its file stays, and so does the caller's.
                UndoImport(day, temporary, original);
                return OpenUrzednikResult.Success();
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

            // A lease of a file another process deleted meanwhile maps the old day.
            RetireLease(date.DayNumber);
            return OpenUrzednikResult.Success();
        }
        finally
        {
            _writes.Release();
        }
    }

    // A day the refresher opened with damaged blocks (#553) is stored only to be kept as it is: the first lookup that read a damaged
    // block would remove or quarantine it, and the next refresh would import it again. Null when the store takes the day.
    private WhiteListFlatFileBlockDamagedError? Refusal(WhiteListFlatFileDay day)
    {
        var damagedBlocks = day.DamagedBlocks;
        if (damagedBlocks.Length == 0 || damagedDay == WhiteListFlatFileDamagedDay.Keep)
            return null;

        return new WhiteListFlatFileBlockDamagedError(
            "A block of the day's file doesn't match its checksum, and the hot store removes or quarantines a damaged day, so it doesn't import it.",
            BlockTable.Offset(damagedBlocks[0]));
    }

    /// <summary>Whether the store refuses a day with damaged blocks (#553): <see cref="WhiteListFlatFileDamagedDay"/> isn't
    /// <see cref="WhiteListFlatFileDamagedDay.Keep"/>.</summary>
    internal bool RefusesDamagedDays => damagedDay != WhiteListFlatFileDamagedDay.Keep;

    internal async Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return OpenUrzednikResult.Success<IReadOnlyList<DateTime>>(ListDays());
        }
        finally
        {
            _writes.Release();
        }
    }

    // Under the lock of the writes. Sorted whatever order the file system lists the files in (NTFS sorts names, ext4 doesn't).
    // Quarantined files (.damaged-…) are neither days nor deleted days: they stay for the app.
    private List<DateTime> ListDays()
    {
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

        return new List<DateTime>(days);
    }

    internal async Task<OpenUrzednikResult> DeleteDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return DeleteDay(day);
        }
        finally
        {
            _writes.Release();
        }
    }

    // A day without a lease in this store: its file is checked at its path before the opening.
    private Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetUnmappedDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        if (!new FileInfo(DayPath(day)).Exists)
            return Missing(day);

        return GetDayCoreAsync(day, cancellationToken);
    }

    // A day whose file isn't there (another process may have deleted it): a lease of it is retired, and GetDayAsync returns NotFoundError.
    private Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> Missing(DateOnly day)
    {
        RetireLease(day.DayNumber);
        return Task.FromResult(new OpenUrzednikResult<WhiteListFlatFileDayInfo>(NotFoundError(day)));
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayCoreAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(day, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(opened.Errors);

        return Info(opened.Value);
    }

    private async Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindCoreAsync(DateOnly day, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken)
    {
        var opened = await OpenAsync(day, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
            return OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(opened.Errors);

        // Stryker disable once Boolean : equivalent outside a race, the opening's own ConfigureAwait(false) left the caller's context; it completes at once, still on that context, only when another lookup stored the day's lease between FindAsync's look at the cache and the opening's lock
        return await Find(day, opened.Value, hashes, cancellationToken).ConfigureAwait(false);
    }

    // The day's info from a lease the lookup acquired, which it gives back.
    private static OpenUrzednikResult<WhiteListFlatFileDayInfo> Info(DayLease lease)
    {
        var info = lease.Lookup.Info;
        lease.Release();
        return OpenUrzednikResult.Success(info);
    }

    // Looks the candidates up in a lease the lookup acquired, which it gives back. An answer known here completes at once, in a task the
    // day's lookups share for the usual ones (DayLookup.Completed, #547).
    private Task<OpenUrzednikResult<WhiteListFlatFileMatch>> Find(DateOnly day, DayLease lease, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken)
    {
        var found = Find(lease, hashes);
        return found.IsFailure ? LookupFailed(day, lease, found, cancellationToken) : lease.Lookup.Completed(found);
    }

    // A lookup that found a damaged block or a prefix index that doesn't fit its list (#560). The index is logged here, once per opened
    // file; the block was logged when its check failed (BlockDamaged). Either fails only this lookup with
    // WhiteListFlatFileDamagedDay.Keep; the other values remove or quarantine the day, which completes asynchronously.
    private Task<OpenUrzednikResult<WhiteListFlatFileMatch>> LookupFailed(DateOnly day, DayLease lease,
        in OpenUrzednikResult<WhiteListFlatFileMatch> found, CancellationToken cancellationToken)
    {
        var damagedBlock = found.Errors[0] as WhiteListFlatFileBlockDamagedError;
        if (damagedBlock is null && lease.TryReportDamagedIndex())
            FileDamaged(day, found.Errors[0]);
        if (damagedDay == WhiteListFlatFileDamagedDay.Keep)
            return lease.Lookup.Completed(found);

        return LookupDamagedAsync(day, lease, damagedBlock is null ? found.Errors : [HandledBlock(damagedBlock)], cancellationToken);
    }

    // The error of a damaged block whose day the store takes out: the lookup's own message says that the day's other lookups still work.
    private WhiteListFlatFileBlockDamagedError HandledBlock(WhiteListFlatFileBlockDamagedError found)
        => new(damagedDay == WhiteListFlatFileDamagedDay.Remove
                ? "A block of the hot store's day file doesn't match its checksum; the store removes the day."
                : "A block of the hot store's day file doesn't match its checksum; the store quarantines the day.",
            found.Offset);

    // Damage a lookup found, with WhiteListFlatFileDamagedDay.Remove or Quarantine: the day's file is recorded as damaged and its lease
    // retired, so later lookups of the day go through the opening, which tries only the rename again if this one fails; then the file is
    // removed or quarantined as a damaged file found by the opening is.
    private async Task<OpenUrzednikResult<WhiteListFlatFileMatch>> LookupDamagedAsync(DateOnly day, DayLease lease,
        IReadOnlyList<OpenUrzednikError> errors, CancellationToken cancellationToken)
    {
        var lookup = (FileDayLookup)lease.Lookup;
        var identity = new FileIdentity(lookup.FileLength, lookup.LastWriteTimeUtc);
        var damaged = new DamagedFile(identity, errors);
        lock (_opening)
        {
            _damaged[day.DayNumber] = damaged;
            Retire(day.DayNumber, lease);
        }

        await HandleDamagedAsync(day, identity, cancellationToken).ConfigureAwait(false);
        return OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(damaged.Errors);
    }

    // Looks the candidates up in a lease the lookup acquired, which it gives back.
    private static OpenUrzednikResult<WhiteListFlatFileMatch> Find(DayLease lease, IReadOnlyList<WhiteListFlatFileHash> hashes)
    {
        try
        {
            return lease.Lookup.Find(hashes);
        }
        finally
        {
            lease.Release();
        }
    }

    // A stored file that failed its check (unmapped by now): recorded, logged in the execution context of the lookup that started the first
    // mapping and reported, then kept, removed or quarantined. Each way, the lookups that waited for the check get its errors. It is
    // recorded first: an exception of the report's handler, or a rename that fails, propagates (ADR-0027) and leaves the file where it was,
    // and the next lookup of the day tries only the rename again (HandleDamagedAsync), without a new check, log or report.
    private async Task DamagedAsync(DateOnly day, DamagedFile damaged, CancellationToken cancellationToken)
    {
        _damaged[day.DayNumber] = damaged;
        FileDamaged(day, damaged.Errors[0]);

        // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
        await HandleDamagedAsync(day, damaged.Identity, cancellationToken).ConfigureAwait(false);
    }

    // A damaged file the opening found, or a prefix index that doesn't fit its list (LookupFailed), logged in the execution context of the
    // lookup that started the opening or found the index first, then reported.
    private void FileDamaged(DateOnly day, OpenUrzednikError error)
    {
        logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store is damaged: {code}; handled by {damagedDay}",
            "date", day.ToIso8601String(), "code", error.Code, "damagedDay", damagedDay);
        Report(day, error);
    }

    // A damaged block the first lookup that read it found, logged once per block in that lookup's execution context, then
    // reported with the error that lookup returns.
    private void BlockDamaged(DateOnly day, long offset)
    {
        logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store has a damaged block at offset {offset}; handled by {damagedDay}",
            "date", day.ToIso8601String(), "offset", offset, "damagedDay", damagedDay);
        Report(day, DayLookup.BlockDamagedError(offset));
    }

    // Tells the store's subscribers of a damage once it is logged, on the thread that found it, so that the app can repair the day (#554).
    // Only with WhiteListFlatFileDamagedDay.Keep: the other values take the day out, and the next refresh or restore brings it back.
    private void Report(DateOnly day, OpenUrzednikError error)
    {
        if (damagedDay == WhiteListFlatFileDamagedDay.Keep)
            Damaged?.Invoke(day, error);
    }

    // Keeps, removes or quarantines a damaged file, if it is still the one that was checked: another process may have replaced it
    // meanwhile, and the next lookup checks that one. A removed or quarantined file's record goes with its import or delete.
    private async Task HandleDamagedAsync(DateOnly day, FileIdentity identity, CancellationToken cancellationToken)
    {
        if (damagedDay == WhiteListFlatFileDamagedDay.Keep)
            return;

        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (identity.IsAt(DayPath(day)))
            {
                if (damagedDay == WhiteListFlatFileDamagedDay.Remove)
                    _ = DeleteDay(day);
                else
                    Quarantine(day);
            }
        }
        finally
        {
            _writes.Release();
        }
    }

    // Renames the day's file to a hidden name, retires its lease and deletes the file; under the lock of the writes.
    private OpenUrzednikResult DeleteDay(DateOnly day)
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

    // Renames a damaged day's file to a hidden .damaged-yyyyMMdd-… name, which the store never lists, reads or deletes; under the lock
    // of the writes. The day has no lease: its file failed its check.
    private void Quarantine(DateOnly day)
    {
        var quarantined = Path.Join(
            Directory, DamagedPrefix + day.ToString(DayNameFormat, System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + DayExtension);
        try
        {
            Rename(DayPath(day), quarantined);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            // Another process deleted the day meanwhile: there is nothing to keep.
        }
    }

    // Retires the day's lease under the lock of the mappings: a first mapping of the old file in progress no longer stores its lease
    // (its lookups open the day again), and one that stored it before is retired here, never left to answer from a day that is gone.
    // A damage recorded for the day is forgotten too: an import, a replace or a delete of the day resets it, even for a file restored
    // with the damaged one's length and last write time.
    private void RetireLease(int number)
    {
        lock (_opening)
        {
            DayLease? lease;
            if (_leases.TryGetValue(number, out lease))
                Retire(number, lease);
            _openings.Remove(number);
            ForgetDamage(number);
        }
    }

    // Forgets the damage recorded for the day: its next lookup checks the file again.
    private void ForgetDamage(int number) => _damaged.TryRemove(number, out _);

    // Removes this lease (not a newer one of the same day) and gives the store's reference back.
    private void Retire(int number, DayLease lease)
    {
        // Stryker disable once Statement : equivalent, a retired lease left in the map can't be acquired (DayLease.TryAcquire refuses it), so the next lookup maps the day again and overwrites the entry; removing it only frees the entry early
        ((ICollection<KeyValuePair<int, DayLease>>)_leases).Remove(new KeyValuePair<int, DayLease>(number, lease));
        lease.Retire();
    }

    // A failed import leaves no file of its own: the day's file goes back where it was, or the store's copy is deleted. The day's own
    // file is never deleted: if it can't go back, it stays under the hidden name, still the day's, and disposing the day deletes it.
    private void UndoImport(WhiteListFlatFileDay day, string temporary, string original)
    {
        if (Moved(day, temporary))
            TryMoveBack(day, original);
        else
            TryDelete(temporary);
    }

    // Whether the day's own file was moved to `temporary` (not copied).
    private static bool Moved(WhiteListFlatFileDay day, string temporary) => string.Equals(day.CurrentPath, temporary, StringComparison.Ordinal);

    private static bool IsNotFound(IOException exception) => exception is FileNotFoundException or DirectoryNotFoundException;

    private void TryMoveBack(WhiteListFlatFileDay day, string original)
    {
        try
        {
            day.TryMoveTo(original, Rename);
        }
        catch (IOException)
        {
            // The file stays under the hidden name, still the day's: disposing the day deletes it (see UndoImport).
        }
        catch (UnauthorizedAccessException)
        {
            // The file stays under the hidden name, still the day's: disposing the day deletes it (see UndoImport).
        }
    }

    // Renames a file; an existing destination fails it.
    private void Rename(string source, string destination) => MoveFile(source, destination, false);

    // The day's working file under the hidden name `temporary`, on the disk: moved, or copied when a store took the file over already. The
    // download client flushed the working file to the disk when it wrote it (BinaryDayWriter for an archive, OpenBinaryAsync's copy); a copy
    // made here is flushed here (#498).
    private void MoveOrCopy(WhiteListFlatFileDay day, string original, string temporary)
    {
        if (!day.TryMoveTo(temporary, Rename))
            CopyToDisk(original, temporary);
    }

    // Copies a stored day to a new file and flushes the copy from the operating system's cache to the disk, so the rename that follows
    // never stores a day whose data a power loss could still lose (#498). A failure propagates with the copy closed: UndoImport deletes it.
    private void CopyToDisk(string source, string destination)
    {
        File.Copy(source, destination);
        using var copy = OpenCopy(destination);
        copy.Flush(flushToDisk: true);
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
            // Left for a later ListDaysAsync (see above).
        }
        catch (UnauthorizedAccessException)
        {
            // Left for a later ListDaysAsync (see above).
        }
    }

    private string DayPath(DateOnly day)
        => Path.Join(Directory, day.ToString(DayNameFormat, System.Globalization.CultureInfo.InvariantCulture) + DayExtension);

    private string HiddenPath(string prefix)
        => Path.Join(Directory, prefix + Guid.NewGuid().ToString("N") + DayExtension);

    private static WhiteListFlatFileDayNotFoundError NotFoundError(DateOnly day)
        => new WhiteListFlatFileDayNotFoundError("The hot store doesn't have the flat file of the requested day.", day.ToPublicDate());

    /// <summary>Whether the store was disposed.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, typeof(WhiteListFlatFileDiskStore));

    /// <summary>The type of the lookup of <paramref name="day"/> while the store has it open, for tests that check how it was opened.</summary>
    /// <returns>The lookup's type, or <see langword="null"/> when the store hasn't opened the day.</returns>
    internal Type? OpenLookupType(DateOnly day)
    {
        _leases.TryGetValue(day.DayNumber, out var lease);
        return lease?.Lookup.GetType();
    }

    // The length and last write time of a day file, as when it was checked.
    private readonly struct FileIdentity(long length, DateTime lastWriteTimeUtc)
    {
        // The length first: it throws FileNotFoundException for a file that isn't there (the last write time doesn't).
        internal static FileIdentity Of(FileInfo file)
        {
            var length = file.Length;
            return new FileIdentity(length, file.LastWriteTimeUtc);
        }

        // Whether the file at `path` is still the one with this identity.
        internal bool IsAt(string path)
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length == length && file.LastWriteTimeUtc == lastWriteTimeUtc;
        }
    }

    // A damaged file kept where it is, with its check's errors.
    private sealed class DamagedFile(FileIdentity identity, IReadOnlyList<OpenUrzednikError> errors)
    {
        internal FileIdentity Identity { get; } = identity;

        internal IReadOnlyList<OpenUrzednikError> Errors { get; } = errors;
    }
}
