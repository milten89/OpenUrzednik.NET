using System.Collections.Concurrent;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
#if !NET
using OpenUrzednik.Http.Infrastructure;
#endif
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// The days of <see cref="WhiteListFlatFileDiskStore"/> in one directory (ADR-0027): the day files <c>yyyyMMdd.bin</c>, the hidden files of
/// imports (<c>.import-…</c>), deleted days (<c>.deleted-…</c>) and quarantined days (<c>.damaged-…</c>), the leases of the mapped days,
/// the first mappings in progress and the lock of the writes. The public class checks the arguments and forwards here.
/// </summary>
/// <remarks>
/// The first lookup of a day in the process maps its file and checks its header and block table (<see cref="MappedDayLookup"/>, #506) on
/// the thread pool, outside the lock of the mappings: concurrent lookups of the day wait for that one opening, lookups of other days
/// don't wait at all. Then each lookup checks the blocks it reads the first time it reads them. A table that the header's checksum doesn't
/// cover makes the opening check the whole file instead (<see cref="BinaryDayValidator"/>, through the mapping; #497). A damaged file is
/// handled as <see cref="WhiteListFlatFileDamagedDay"/> says; a damaged block found by a lookup fails only the lookups that read it with
/// <see cref="WhiteListFlatFileDamagedDay.Keep"/>, and removes or quarantines the day with the other values.
/// </remarks>
/// <param name="directory">The directory of the days.</param>
/// <param name="damagedDay">What to do with a stored file that fails its check.</param>
/// <param name="logger">The logger of the damaged files.</param>
internal sealed class DayDirectory(string directory, WhiteListFlatFileDamagedDay damagedDay, IOpenUrzednikLogger logger) : IDisposable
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
    // quarantine failed or is in progress; an import or a delete of the day forgets its entry.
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
    /// Runs after a first mapping of a day mapped its file, before it checks the header's checksum and the table, with the day and the
    /// mapping's token; tests make the opening wait there.
    /// </summary>
    internal Func<DateOnly, CancellationToken, Task>? AfterMapping { get; set; }

    /// <summary>Checks a mapped day file (its stream, the day, the token); tests count the checks or make one wait.</summary>
    internal Func<Stream, DateOnly, CancellationToken, Task<OpenUrzednikResult<BinaryDayInfo>>> Validate { get; set; } = BinaryDayValidator.ValidateAsync;

    /// <summary>The lock of the writes (imports, lists and deletes); tests hold it to make a write wait.</summary>
    internal SemaphoreSlim Writes => _writes;

    /// <summary>
    /// The info of a stored day; the file must still be there (another process may have deleted or replaced it). Completes at once when
    /// the day is mapped already.
    /// </summary>
    internal Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var number = day.DayNumber;
        var file = new FileInfo(DayPath(day));
        if (!file.Exists)
        {
            RetireLease(number);
            return Task.FromResult(new OpenUrzednikResult<WhiteListFlatFileDayInfo>(NotFoundError(day)));
        }

        // The cached mapping of the same file answers here, without an async method's state machine (performance.md).
        DayLease? lease;
        if (_leases.TryGetValue(number, out lease))
        {
            if (!lease.Maps(file))
                Retire(number, lease);
            else if (lease.TryAcquire())
                return Task.FromResult(Info(lease));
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

            var temporary = HiddenPath(ImportPrefix);
            var original = day.CurrentPath;
            try
            {
                // The download client flushed the day's working file to the disk when it wrote it (BinaryDayWriter for an archive,
                // OpenBinaryAsync's copy); a copy made here is flushed here (#498).
                if (!day.TryMoveTo(temporary, Rename))
                    CopyToDisk(original, temporary);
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

    // Looks the candidates up in a lease the lookup acquired, which it gives back. A damaged block fails only this lookup with
    // WhiteListFlatFileDamagedDay.Keep; the other values remove or quarantine the day, which completes asynchronously.
    private Task<OpenUrzednikResult<WhiteListFlatFileMatch>> Find(DateOnly day, DayLease lease, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken)
    {
        var found = Find(lease, hashes);
        var damagedBlock = found.IsFailure ? found.Errors[0] as WhiteListFlatFileBlockDamagedError : null;
        return damagedBlock is null || damagedDay == WhiteListFlatFileDamagedDay.Keep
            ? Task.FromResult(found)
            : BlockDamagedAsync(day, lease, damagedBlock, cancellationToken);
    }

    // A damaged block a lookup found, with WhiteListFlatFileDamagedDay.Remove or Quarantine: the day's file is recorded as damaged and
    // its lease retired, so later lookups of the day go through the opening, which tries only the rename again if this one fails; then
    // the file is removed or quarantined as a damaged file found by the opening is.
    private async Task<OpenUrzednikResult<WhiteListFlatFileMatch>> BlockDamagedAsync(DateOnly day, DayLease lease,
        WhiteListFlatFileBlockDamagedError found, CancellationToken cancellationToken)
    {
        var lookup = (MappedDayLookup)lease.Lookup;
        var identity = new FileIdentity(lookup.FileLength, lookup.LastWriteTimeUtc);
        var damaged = new DamagedFile(identity, [new WhiteListFlatFileBlockDamagedError(
            damagedDay == WhiteListFlatFileDamagedDay.Remove
                ? "A block of the hot store's day file doesn't match its checksum; the store removes the day."
                : "A block of the hot store's day file doesn't match its checksum; the store quarantines the day.",
            found.Offset)]);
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

    // Waits for the day's first mapping: the one in progress, or a new one. A lookup that is cancelled stops waiting; the last one to
    // stop cancels the mapping, so a cancelled lookup never leaves the day mapped, nor makes another lookup of the day fail.
    private async Task<OpenUrzednikResult<DayLease>> OpenAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var number = day.DayNumber;
        while (true)
        {
            // A damaged file still in place answers with its check's errors, without a second check or log, until another file takes
            // its place or an import or a delete of the day forgets it: one kept stays, and one whose removal or quarantine failed is
            // tried again (that failure propagates again).
            DamagedFile? damaged;
            if (_damaged.TryGetValue(number, out damaged) && damaged.Identity.IsAt(DayPath(day)))
            {
                await HandleDamagedAsync(day, damaged.Identity, cancellationToken).ConfigureAwait(false);
                return OpenUrzednikResult.Failure<DayLease>(damaged.Errors);
            }

            DayOpening? opening;
            lock (_opening)
            {
                // Stryker disable once Statement : equivalent, the first mapping checks the flag again once it mapped and checked the day and throws the same ObjectDisposedException, for a good file (its guard unmaps the day), a damaged one (left as it is) or a missing one; this check only spares the mapping in a race with Dispose
                ThrowIfDisposed();

                // Another lookup may have mapped the day meanwhile.
                DayLease? cached;
                if (_leases.TryGetValue(number, out cached) && cached.TryAcquire())
                    return new OpenUrzednikResult<DayLease>(cached);

                if (!_openings.TryGetValue(number, out opening))
                {
                    var started = new DayOpening();
                    _openings.Add(number, started);
                    started.Start(Task.Run(() => OpenDayAsync(day, started)));

                    // A mapping every lookup stopped waiting for may still fail: its exception is observed here, not left unobserved.
                    // Stryker disable once Statement : equivalent, only marks a failure no lookup waits for any more as observed
                    _ = started.Mapping.ContinueWith(static task => _ = task.Exception, TaskScheduler.Default);
                    opening = started;
                }

                opening.Waiters++;
            }

            OpenUrzednikResult<DayLease> opened;
            try
            {
                opened = await opening.Mapping.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Leave(number, opening);
                throw;
            }

            if (opened.IsFailure || opened.Value.TryAcquire())
                return opened;

            // A delete or an import of the day retired the new lease before this lookup took it: open the day again.
        }
    }

    // A lookup that stopped waiting for a first mapping; the last one cancels it, unless it ended meanwhile. The cancellation runs
    // outside the lock: its callbacks may resume the mapping on this thread.
    private void Leave(int number, DayOpening opening)
    {
        bool abandoned;
        lock (_opening)
            abandoned = --opening.Waiters == 0 && Unregister(number, opening);
        if (abandoned)
            opening.Cancel();
    }

    // A first mapping, on the thread pool: maps and checks the day for every lookup waiting for it, then stores the day's lease, unless
    // a delete or an import of the day came first (the lookups then open the day again) or the store was disposed (the lookups then
    // throw, and a damaged file is left as it is). A damaged file is handled as the options say.
    private async Task<OpenUrzednikResult<DayLease>> OpenDayAsync(DateOnly day, DayOpening opening)
    {
        var number = day.DayNumber;
        try
        {
            // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
            var opened = await MapAsync(day, opening).ConfigureAwait(false);
            if (opened.IsFailure)
            {
                // Disposed during the check: the lookups throw, as they do for a good file, and a damaged file is left as it is.
                ThrowIfDisposed();
                var damaged = opening.Damaged;
                if (damaged is not null)
                {
                    // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
                    await DamagedAsync(day, damaged, opening.Token).ConfigureAwait(false);
                }

                return OpenUrzednikResult.Failure<DayLease>(opened.Errors);
            }

            using var guard = new DisposeGuard<MappedDayLookup>(opened.Value);
            lock (_opening)
            {
                // Under the lock of the mappings: Dispose either retires this lease or this sees its flag (and the guard unmaps the day).
                ThrowIfDisposed();
                var lookup = guard.Value;
                var lease = new DayLease(lookup, lookup.FileLength, lookup.LastWriteTimeUtc);
                guard.Release();
                if (Unregister(number, opening))
                    _leases[number] = lease;
                else
                    lease.Retire();
                return new OpenUrzednikResult<DayLease>(lease);
            }
        }
        finally
        {
            lock (_opening)
                Unregister(number, opening);
        }
    }

    // Maps the day's file and checks its header and block table; a table the header's checksum doesn't cover makes it check the whole
    // file, through the mapping. A damaged file's errors and identity go to the opening.
    private async Task<OpenUrzednikResult<MappedDayLookup>> MapAsync(DateOnly day, DayOpening opening)
    {
        var path = DayPath(day);
        FileIdentity identity;
        OpenUrzednikResult<MappedDayLookup> opened;
        try
        {
            // The file's identity first: if another process replaces the file in between, the identity is older than the file, so a
            // damaged replacement is checked again rather than a good one taken for damaged.
            identity = FileIdentity.Of(new FileInfo(path));
            opened = MappedDayLookup.Open(path, day);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            return new(NotFoundError(day));
        }

        IReadOnlyList<OpenUrzednikError> errors;
        if (opened.IsSuccess)
        {
            OpenUrzednikResult<BinaryDayInfo> validated;
            using (var guard = new DisposeGuard<MappedDayLookup>(opened.Value))
            {
                var afterMapping = AfterMapping;
                if (afterMapping is not null)
                {
                    // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
                    await afterMapping(day, opening.Token).ConfigureAwait(false);
                }

                var lookup = guard.Value;
                lookup.OnBlockDamaged = offset => BlockDamaged(day, offset);
                if (lookup.TableValid)
                {
                    guard.Release();
                    return opened;
                }

                using (var stream = lookup.OpenRead())
                {
                    // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
                    validated = await Validate(stream, day, opening.Token).ConfigureAwait(false);
                }
                if (validated.IsSuccess)
                {
                    // Every block passed the whole check, against a table that matches by now (the file was rewritten in place).
                    lookup.MarkAllVerified();
                    guard.Release();
                    return opened;
                }
            }

            errors = validated.Errors;
        }
        else
        {
            errors = opened.Errors;
        }

        opening.Damaged = new DamagedFile(identity, errors);
        return OpenUrzednikResult.Failure<MappedDayLookup>(errors);
    }

    // A stored file that failed its check (unmapped by now): logged in the execution context of the lookup that started the first
    // mapping, recorded, then kept, removed or quarantined. Each way, the lookups that waited for the check get its errors. It is
    // recorded before the rename: a rename that fails propagates (ADR-0027) and leaves the file where it was, and the next lookup of the
    // day tries only the rename again (HandleDamagedAsync), without a new check or log.
    private async Task DamagedAsync(DateOnly day, DamagedFile damaged, CancellationToken cancellationToken)
    {
        logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store is damaged: {code}; handled by {damagedDay}",
            "date", day.ToIso8601String(), "code", damaged.Errors[0].Code, "damagedDay", damagedDay);
        _damaged[day.DayNumber] = damaged;

        // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
        await HandleDamagedAsync(day, damaged.Identity, cancellationToken).ConfigureAwait(false);
    }

    // A damaged block the first lookup that read it found, logged once per block in that lookup's execution context.
    private void BlockDamaged(DateOnly day, long offset)
        => logger.Log(OpenUrzednikLogLevel.Warning, WhiteListFlatFileEvents.StoredDayDamaged, null,
            "MF White List flat file of {date} in the disk store has a damaged block at offset {offset}; handled by {damagedDay}",
            "date", day.ToIso8601String(), "offset", offset, "damagedDay", damagedDay);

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
    // A damage recorded for the day is forgotten too: an import or a delete of the day resets it, even for a file restored with the
    // damaged one's length and last write time.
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

    // Removes this first mapping (not a newer one of the same day) from the ones in progress; under the lock of the mappings.
    private bool Unregister(int number, DayOpening opening)
        => ((ICollection<KeyValuePair<int, DayOpening>>)_openings).Remove(new KeyValuePair<int, DayOpening>(number, opening));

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

    // A first mapping of a day in progress, shared by the lookups waiting for it. `Waiters` is changed only under the lock of the
    // mappings; the last waiter to stop cancels the token. `Damaged` is the damaged file the check found, if it found one.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The CancellationTokenSource has no timer (no CancelAfter) and no one reads its WaitHandle, so it holds no unmanaged resource; not disposing it lets the last waiter cancel it at any time, even after the mapping ended.")]
    private sealed class DayOpening
    {
        private readonly CancellationTokenSource _cancellation = new();

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "MA0191:Do not use the null-forgiving operator", Justification = "Two-phase start: the mapping task refers to this opening, so it can't be a constructor argument; the one caller calls Start right after the constructor, under the mappings' lock, before any other lookup can see the opening.")]
        internal Task<OpenUrzednikResult<DayLease>> Mapping { get; private set; } = null!;

        internal int Waiters { get; set; }

        internal DamagedFile? Damaged { get; set; }

        internal CancellationToken Token => _cancellation.Token;

        internal void Start(Task<OpenUrzednikResult<DayLease>> mapping) => Mapping = mapping;

        internal void Cancel() => _cancellation.Cancel();
    }
}
