using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Stores;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The default hot store (ADR-0027): each day is its binary day file, <c>yyyyMMdd.bin</c> in a directory on the local disk, mapped into
/// memory for lookups. A lookup reads one slot of a prefix index and binary-searches a bucket of about 50 hashes; the operating system's
/// page cache keeps the pages in use, so the process holds little memory of its own and processes on one machine share the pages.
/// </summary>
/// <remarks>
/// <para>
/// An import takes the day's working file over (a rename when the work directory is on the same volume, else a copy), so a day needs no
/// second copy on disk. It writes the file under a hidden name (<c>.import-…</c>) and renames it into place, so a reader sees the whole
/// day or none, never a partial file. A day the directory already has stays, also when another process stored it during the import: the
/// import then leaves the day's working file to the caller and returns success.
/// </para>
/// <para>
/// A lookup that is running keeps its day mapped until it ends, even when the day is deleted meanwhile. Deleting a day renames
/// its file to a hidden <c>.deleted-…</c> name; when the operating system refuses to delete a file still mapped (another process, older
/// Windows), it stays there until <see cref="ListDaysAsync"/> finds it again. Files of an import a crash interrupted (<c>.import-…</c>)
/// are left alone, because another process might be importing: delete them when no process uses the directory.
/// </para>
/// <para>
/// The store trusts its directory: it checks a file's header, masks and length when it maps it, not its checksum (checked on import).
/// Only the app should write there. An <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the directory (a full
/// disk, a missing permission) propagates after clean-up: no partial file stays, and a failed import leaves the stored days as they were.
/// The day's own working file is never deleted: one that can't be moved back stays under its hidden import name, still the day's, and
/// disposing the day deletes it.
/// Writes in one process are serialized; the store is thread-safe. Dispose it to unmap its days.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileDiskStore : IWhiteListFlatFileStore, IDisposable
{
    private readonly DayDirectory _days;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskStore"/> class in the default directory, a fixed folder under
    /// <see cref="Environment.SpecialFolder.LocalApplicationData"/>.
    /// </summary>
    public WhiteListFlatFileDiskStore()
        : this(options: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskStore"/> class.
    /// </summary>
    /// <param name="options">The store's settings, validated here (<see cref="WhiteListFlatFileDiskStoreOptions.Validate"/>);
    /// <see langword="null"/> uses the defaults.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public WhiteListFlatFileDiskStore(WhiteListFlatFileDiskStoreOptions? options = null)
    {
        options?.Validate();
        _days = new DayDirectory(options?.Directory
            ?? DayDirectory.DefaultDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
    }

    /// <summary>The days' directory and files; tests reach its paths and its delete through it.</summary>
    internal DayDirectory Days => _days;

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
    /// <remarks>It checks that the day's file is there, so a day another process deleted or replaced is noticed here.</remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The day's file can't be read or mapped.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>> GetDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileDayInfo>>(cancellationToken)
            : Task.FromResult(_days.GetDay(DateOnly.FromDateTime(day)));

    /// <inheritdoc/>
    /// <remarks>
    /// It answers from the day's cached mapping when there is one, without checking the file again: a day that another process deleted
    /// or replaced is noticed by <see cref="GetDayAsync"/>, which the verifier calls before every check.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="IOException">The day's file can't be read or mapped.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file.</exception>
    public Task<OpenUrzednikResult<WhiteListFlatFileMatch>> FindAsync(DateTime day, IReadOnlyList<WhiteListFlatFileHash> hashes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        if (hashes.Count == 0)
            throw new ArgumentException("The list of hashes to look up is empty.", nameof(hashes));

        return cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<WhiteListFlatFileMatch>>(cancellationToken)
            : Task.FromResult(_days.Find(DateOnly.FromDateTime(day), hashes));
    }

    /// <inheritdoc/>
    /// <remarks>It also deletes the hidden files of deleted days that the operating system refused to delete before.</remarks>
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
    /// Unmaps the days the store holds (a lookup that is running finishes first; one that is just mapping a day throws
    /// <see cref="ObjectDisposedException"/>) and releases the store. The files stay on disk. Calling it again does nothing.
    /// </summary>
    public void Dispose() => _days.Dispose();
}
