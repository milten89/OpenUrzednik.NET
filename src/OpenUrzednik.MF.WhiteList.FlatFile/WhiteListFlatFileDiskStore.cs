using OpenUrzednik.Core;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The default hot store (ADR-0027): each day is its binary day file, <c>yyyyMMdd.bin</c> in a directory on the local disk, which the
/// store reads with the method <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/> says. Mapped into memory (the default), a
/// lookup reads one slot of a prefix index and searches a bucket of about 50 hashes by interpolation on their first eight bytes; the
/// operating system's page cache keeps the pages in use, so the process holds little memory of its own and processes on one machine
/// share the pages. With file reads (<see cref="WhiteListFlatFileReadMethod.RandomAccess"/>) the store keeps the two prefix indexes in
/// memory and reads one bucket of each list it searches, and maps nothing.
/// </summary>
/// <remarks>
/// <para>
/// An import takes the day's working file over (a rename when the work directory is on the same volume, else a copy), so a day needs no
/// second copy on disk. It writes the file under a hidden name (<c>.import-…</c>) and renames it into place, so a reader sees the whole
/// day or none, never a partial file. A day the directory already has stays, also when another process stored it during the import: the
/// import then leaves the day's working file to the caller and returns success.
/// </para>
/// <para>
/// The day's file reaches the disk before that rename (<see cref="FileStream.Flush(bool)"/> with <see langword="true"/>), so after a
/// power loss a stored day doesn't miss data the operating system still held in its cache. The rename itself isn't flushed, since .NET
/// has no API for it (on Linux and macOS a flush of the directory): a power loss or an operating system crash just after an import can
/// lose the day, and the next refresh imports it again. A work directory on another volume than this one makes the operating system copy
/// the file instead of renaming it, and that copy isn't flushed: keep both on one volume, as the defaults are.
/// </para>
/// <para>
/// A lookup that is running keeps its day mapped until it ends, even when the day is deleted meanwhile. Deleting a day renames
/// its file to a hidden <c>.deleted-…</c> name; when the operating system refuses to delete a file still mapped (another process, older
/// Windows), it stays there until <see cref="ListDaysAsync"/> finds it again. Files of an import a crash interrupted (<c>.import-…</c>)
/// are left alone, because another process might be importing: delete them when no process uses the directory.
/// </para>
/// <para>
/// The first lookup of a day in the process maps its file and checks the header, the length against the counts, the header's XXH128
/// of the header and the block table, and the masks with their blocks; concurrent lookups of that day wait for it, lookups of other
/// days don't. Each lookup then checks the 4 KiB blocks it reads against their XXH3-64 in the table, the first time any lookup reads
/// them, so a day answers after a few milliseconds instead of a full check (#506). A block that doesn't match (changed on disk, a bit
/// error) fails the lookups that read it with <see cref="WhiteListFlatFileBlockDamagedError"/>, logs
/// <see cref="WhiteListFlatFileLogEvents.StoredDayDamaged"/> once, and with <see cref="WhiteListFlatFileDamagedDay.Keep"/> the
/// lookups that read other blocks still answer. A prefix index entry that doesn't fit its list although its block passed the check (a
/// file written or rewritten with it, or changed after the check) fails the lookups that read it with
/// <see cref="WhiteListFlatFileHeaderInvalidError"/> (<c>activeIndex</c> or <c>exemptIndex</c>) and is handled the same way, logged once
/// per opened file, however many lookups or entries fail (#560). A table that doesn't match the header's checksum can't vouch for the blocks, so the
/// opening fails with <see cref="WhiteListFlatFileChecksumMismatchError"/> (<c>XXH128</c>), without a check of the whole file. A file
/// that fails the opening (an interrupted copy, a damaged header, table or masks, other bytes than zeros before the table) makes that
/// call return its <see cref="Core.Errors.IntegrityCheckFailedError"/>, logs <see cref="WhiteListFlatFileLogEvents.StoredDayDamaged"/>
/// and fails every lookup of the day. Either way the file is kept, removed or quarantined as
/// <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> says. A removal or quarantine that the operating system refuses
/// propagates, and the next lookup of the day tries only that again, without a new check. An
/// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the directory (a full disk, a missing permission) propagates
/// after clean-up: no partial file stays, and a failed import leaves the stored days as they were
/// (for a replace, see <see cref="ReplaceAsync"/>). The day's own working file is never deleted: one that can't be moved back stays under
/// its hidden import name, still the day's, and disposing the day deletes it. A day that <see cref="WhiteListFlatFileRefresher"/> imports from a damaged archive as a last resort
/// (#553) is stored with its damaged blocks when <see cref="WhiteListFlatFileDiskStoreOptions.DamagedDay"/> is
/// <see cref="WhiteListFlatFileDamagedDay.Keep"/>, and the lookups find them as above; with the other values the import returns the
/// <see cref="WhiteListFlatFileBlockDamagedError"/> of its first damaged block and stores nothing.
/// </para>
/// <para>
/// With <see cref="WhiteListFlatFileDamagedDay.Keep"/> the store also raises <see cref="DayDamaged"/> for each damage it logs (#554), and
/// <see cref="ReplaceAsync"/> puts a whole day in the damaged one's place: <see cref="WhiteListFlatFileRefresher.RepairAsync"/> gets
/// that day from the archives or the ministry. A replace never changes the stored file in place. It writes the new day under a hidden
/// <c>.import-…</c> name, as an import does, and renames it over the stored file; lookups already running finish on the old file. On
/// Windows a file that is open or mapped can't be renamed over, so there the store renames the old file to a <c>.deleted-…</c> name
/// first, and a lookup that opens the day between the two renames finds none. Another process that shares
/// the directory goes on reading the old file until its next <see cref="GetDayAsync"/>.
/// </para>
/// <para>
/// Writes in one process are serialized; the store is thread-safe. Dispose it to unmap or close its days.
/// </para>
/// <para>
/// The directory belongs to the app and to the processes that share it through a store: while the app runs, nothing else may write to,
/// truncate or replace the files in it. When another process truncates a file the store has mapped (a <c>truncate</c> command, an
/// editor, a restore that writes in place), the next read of a page past the new end crashes the app. On Linux (tested with .NET 10) the
/// read faults (the kernel sends SIGBUS), and the runtime turns that into a fatal <see cref="AccessViolationException"/> that no <c>catch</c> handles: the
/// process aborts (exit code 134). The operating system doesn't prevent it, because file locks on Linux and macOS are advisory:
/// <see cref="FileShare.Read"/> | <see cref="FileShare.Delete"/> on the mapped file keeps no other process out. On Windows that share
/// mode makes the operating system refuse other writers, but it lets them delete or rename the file. On Linux a file that another process
/// deletes or renames while it is mapped is harmless: the mapping stays valid until the store unmaps it. A file rewritten in place
/// doesn't crash the app, but the lookups read whatever the file holds then. To restore a day from a backup, import it, or replace the
/// stored one with <see cref="ReplaceAsync"/>; don't copy over its file. The store never changes a stored file in place: it moves or
/// copies the day into a hidden file that is already flushed, then renames it into place, and it deletes, renames or replaces a day's
/// file, never edits it. With <see cref="WhiteListFlatFileReadMethod.RandomAccess"/> the store holds the file open instead of mapped, with the same sharing: another process that truncates it makes the next lookup that
/// reads past the new end throw an <see cref="EndOfStreamException"/> (an <see cref="IOException"/>) instead of crashing the app, and a
/// file rewritten in place is read as it is then. A block is checked against the block table the first time any lookup reads it, so a
/// block rewritten after that isn't caught by later lookups; the prefix indexes are the ones the opening read and checked.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileDiskStore : IWhiteListFlatFileStore, IWhiteListFlatFileReplaceableStore, IWhiteListFlatFileDamageSource, IDisposable
{
    private readonly DayDirectory _days;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskStore"/> class in the default directory, a fixed folder under
    /// <see cref="Environment.SpecialFolder.LocalApplicationData"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The machine has no <see cref="Environment.SpecialFolder.LocalApplicationData"/> folder.</exception>
    public WhiteListFlatFileDiskStore()
        : this(options: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskStore"/> class.
    /// </summary>
    /// <param name="options">The store's settings, validated here (<see cref="WhiteListFlatFileDiskStoreOptions.Validate"/>) and read
    /// once; <see langword="null"/> uses the defaults.</param>
    /// <param name="telemetry">The logger of <see cref="WhiteListFlatFileLogEvents.StoredDayDamaged"/>; <see langword="null"/>, or a
    /// <see cref="OpenUrzednikTelemetry.Logger"/> left <see langword="null"/>, logs nothing. The store starts no spans and records no
    /// metrics: a check's span is current when the verifier calls it. Concurrent first lookups of a day share one check, so its warning
    /// is written in the context (span) of the lookup that started the check, which may have stopped waiting by then.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    /// <exception cref="InvalidOperationException">No <see cref="WhiteListFlatFileDiskStoreOptions.Directory"/> is set and the machine has
    /// no <see cref="Environment.SpecialFolder.LocalApplicationData"/> folder for the default one.</exception>
    public WhiteListFlatFileDiskStore(WhiteListFlatFileDiskStoreOptions? options = null, OpenUrzednikTelemetry? telemetry = null)
    {
        options?.Validate();
        _days = new DayDirectory(
            options?.Directory ?? DayDirectory.DefaultDirectory(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify)),
            options?.DamagedDay ?? WhiteListFlatFileDamagedDay.Keep,
            telemetry?.Logger ?? NullOpenUrzednikLogger.Instance,
            options?.ReadMethod ?? WhiteListFlatFileReadMethod.MemoryMapped)
        {
            Damaged = (day, error) => DayDamaged?.Invoke(this, new WhiteListFlatFileDayDamagedEventArgs(day.ToPublicDate(), error)),
        };
    }

    /// <summary>
    /// Raised when the store finds a stored day damaged and keeps it (<see cref="WhiteListFlatFileDamagedDay.Keep"/>; with the other
    /// values the store takes the day out and raises nothing), right after it logs
    /// <see cref="WhiteListFlatFileLogEvents.StoredDayDamaged"/>: once for a file that fails its opening, once per opened file for a
    /// prefix index that doesn't fit its list, and once per opened file for each damaged 4 KiB block. See
    /// <see cref="IWhiteListFlatFileDamageSource.DayDamaged"/> for what a handler may do.
    /// </summary>
    /// <remarks>
    /// A damaged block or index is found on the lookup's own thread, and a file that fails its opening on a thread of the thread pool,
    /// which the day's first lookups wait for: an exception of a handler fails those lookups. The store reports what it finds itself: when
    /// several processes share the directory, each hears only of the damage its own lookups read.
    /// </remarks>
    public event EventHandler<WhiteListFlatFileDayDamagedEventArgs>? DayDamaged;

    /// <summary>The days' directory and files; tests reach its paths and its delete through it.</summary>
    internal DayDirectory Days => _days;

    /// <summary>Whether the store refuses a day with damaged blocks (#553); the refresher then doesn't open the day again.</summary>
    internal bool RefusesDamagedDays => _days.RefusesDamagedDays;

    /// <inheritdoc/>
    /// <remarks>
    /// The day's working file becomes the stored file; the day reads it from there and disposing the day leaves it. When the directory
    /// already has the day, the working file stays the day's own.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store or <paramref name="day"/> was disposed.</exception>
    /// <exception cref="IOException">The day can't be written to the directory (e.g. a full disk); the stored days are unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write to the directory; the stored days are unchanged.</exception>
    public Task<OpenUrzednikResult> ImportAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);

        return _days.ImportAsync(day, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The day's working file becomes the stored file, as in <see cref="ImportAsync"/>, in one rename; while the stored file is open on
    /// Windows, the day is missing for a moment (see the class remarks). When another process stores the day in that moment, its
    /// file stays and the call succeeds. A damage found before is forgotten, and the next lookup opens and checks the new file.
    /// A day with damaged blocks (#553) is refused with its first block's <see cref="WhiteListFlatFileBlockDamagedError"/>.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store or <paramref name="day"/> was disposed.</exception>
    /// <exception cref="IOException">The day can't be written to the directory (e.g. a full disk). The stored day stays, except when the
    /// swap took two renames (see the class remarks), the second one failed and the old file couldn't be put back either: the day is then
    /// missing, and a refresh or a restore brings it back.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write to the directory. The stored day stays, except in the case
    /// above.</exception>
    public Task<OpenUrzednikResult> ReplaceAsync(WhiteListFlatFileDay day, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(day);

        return _days.ReplaceAsync(day, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It checks that the day's file is there, so a day another process deleted or replaced is noticed here; a replaced file is checked
    /// in full again. It completes at once when the day is mapped already; the first call of a day maps and checks its file (see the
    /// class remarks).
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed (also while the day's first check runs).</exception>
    /// <exception cref="IOException">The day's file can't be read or mapped, or a damaged file can't be removed or quarantined (the
    /// file then stays, and the next call tries again).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file, or not remove or quarantine a damaged
    /// one.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileDayInfo>>(cancellationToken)
            : _days.GetDayAsync(DateOnly.FromDateTime(day), cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// It answers from the day's cached mapping when there is one, without checking the file again, and then completes at once: a day
    /// that another process deleted or replaced is noticed by <see cref="GetDayAsync"/>, which the verifier calls before every check. The
    /// first call of a day maps and checks its file (see the class remarks).
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed (also while the day's first check runs).</exception>
    /// <exception cref="IOException">The day's file can't be read or mapped, or a damaged file can't be removed or quarantined (the
    /// file then stays, and the next call tries again).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file, or not remove or quarantine a damaged
    /// one.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count == 0)
            throw new ArgumentException("The list of hashes to look up is empty.", nameof(hashes));

        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileMatch>>(cancellationToken)
            : _days.FindAsync(DateOnly.FromDateTime(day), hashes, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// It also deletes the hidden files of deleted days that the operating system refused to delete before. Quarantined files
    /// (<c>.damaged-…</c>, see <see cref="WhiteListFlatFileDamagedDay.Quarantine"/>) aren't listed, and stay.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The directory can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the directory.</exception>
    public Task<OpenUrzednikResult<IReadOnlyList<DateTime>>> ListDaysAsync(CancellationToken cancellationToken = default)
        => _days.ListDaysAsync(cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// The day's file is renamed to a hidden name, then deleted; when the operating system refuses to delete it yet (a lookup of another
    /// process holds it mapped), it stays until <see cref="ListDaysAsync"/> finds it again. That isn't a failure: the day is gone.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The day's file can't be renamed; the day stays.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not rename the day's file; the day stays.</exception>
    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => _days.DeleteDayAsync(DateOnly.FromDateTime(day), cancellationToken);

    /// <summary>
    /// Unmaps the days the store holds (a lookup that is running finishes first; one that is just mapping or checking a day throws
    /// <see cref="ObjectDisposedException"/>, and the day is unmapped when its check ends; a damaged file it found is then left as it is)
    /// and releases the store. The files stay on disk. Calling it again does nothing.
    /// </summary>
    public void Dispose() => _days.Dispose();
}
