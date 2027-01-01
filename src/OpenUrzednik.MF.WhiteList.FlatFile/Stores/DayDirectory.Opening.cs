using OpenUrzednik.Core;
#if !NET
using OpenUrzednik.Http.Infrastructure;
#endif
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

// The opening path of DayDirectory: a day's first mapping, shared by the lookups that wait for it, and the check of its file. A file
// of its own so that its mutants get a mutation shard of their own (#573, ADR-0028's split by file); the class's description is in
// DayDirectory.cs.
internal sealed partial class DayDirectory
{
    // Waits for the day's first mapping: the one in progress, or a new one. A lookup that is cancelled stops waiting; the last one to
    // stop cancels the mapping, so a cancelled lookup never leaves the day mapped, nor makes another lookup of the day fail.
    private async Task<OpenUrzednikResult<DayLease>> OpenAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var number = day.DayNumber;
        while (true)
        {
            // A damaged file still in place answers with its check's errors, without a second check or log, until another file takes
            // its place or an import, a replace or a delete of the day forgets it: one kept stays, and one whose removal or quarantine
            // failed is tried again (that failure propagates again).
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

            // A delete, a replace or an import of the day retired the new lease before this lookup took it: open the day again.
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
    // a delete, a replace or an import of the day came first (the lookups then open the day again) or the store was disposed (the
    // lookups then throw, and a damaged file is left as it is). A damaged file is handled as the options say.
    private async Task<OpenUrzednikResult<DayLease>> OpenDayAsync(DateOnly day, DayOpening opening)
    {
        var number = day.DayNumber;
        try
        {
            var path = DayPath(day);

            // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
            var opened = await MapAsync(day, path, opening).ConfigureAwait(false);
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

            using var guard = new DisposeGuard<FileDayLookup>(opened.Value);
            lock (_opening)
            {
                // Under the lock of the mappings: Dispose either retires this lease or this sees its flag (and the guard unmaps the day).
                ThrowIfDisposed();
                var lookup = guard.Value;
                var lease = new DayLease(lookup, path, lookup.FileLength, lookup.LastWriteTimeUtc);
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

    // Opens the day's file at `path` with the store's read method and checks its header, its block table and its masks
    // (FileDayLookup.Open). A damaged file's errors and identity go to the opening.
    private async Task<OpenUrzednikResult<FileDayLookup>> MapAsync(DateOnly day, string path, DayOpening opening)
    {
        FileIdentity identity;
        OpenUrzednikResult<FileDayLookup> opened;
        try
        {
            // The file's identity first: if another process replaces the file in between, the identity is older than the file, so a
            // damaged replacement is checked again rather than a good one taken for damaged.
            identity = FileIdentity.Of(new FileInfo(path));
            opened = FileDayLookup.Open(readMethod, path, day);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            return new(NotFoundError(day));
        }

        using var guard = new DisposeGuard<FileDayLookup>(opened.IsSuccess ? opened.Value : null);
        var afterMapping = AfterMapping;
        if (afterMapping is not null)
        {
            // Stryker disable once Boolean : equivalent, a first mapping runs on the thread pool (Task.Run), where no SynchronizationContext is captured
            await afterMapping(day, opening.Token).ConfigureAwait(false);
        }

        if (opened.IsFailure)
        {
            opening.Damaged = new DamagedFile(identity, opened.Errors);
            return opened;
        }

        guard.Value.OnBlockDamaged = offset => BlockDamaged(day, offset);
        guard.Release();
        return opened;
    }

    // Removes this first mapping (not a newer one of the same day) from the ones in progress; under the lock of the mappings.
    private bool Unregister(int number, DayOpening opening)
        => ((ICollection<KeyValuePair<int, DayOpening>>)_openings).Remove(new KeyValuePair<int, DayOpening>(number, opening));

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
