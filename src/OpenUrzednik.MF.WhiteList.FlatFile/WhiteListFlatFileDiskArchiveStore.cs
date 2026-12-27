using System.Globalization;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The built-in archive store (ADR-0027): each day's archive is one file, <c>yyyyMMdd.archive</c> in a directory on the local disk,
/// holding the bytes the archive format encoded, unchanged, and after a <see cref="ReplaceAsync"/> the archive it replaced,
/// <c>yyyyMMdd.previous</c>.
/// </summary>
/// <remarks>
/// <para>
/// A save writes the archive under a hidden name (<c>.save-…</c>), flushes it to the disk and renames it into place, so a reader sees
/// the whole archive or none. A day the directory already has stays, also when another process saved it during the save. With
/// <see cref="WhiteListFlatFileDiskArchiveStoreOptions.MaxTotalBytes"/>, each save then deletes the oldest archives until the rest fit,
/// never the one just saved; a day's previous archive counts with it.
/// </para>
/// <para>
/// A replace writes and flushes the new archive under a hidden name, renames it to <c>yyyyMMdd.next</c>, then drops the day's old
/// previous archive, renames the current archive to <c>yyyyMMdd.previous</c> and the new one to <c>yyyyMMdd.archive</c>. A crash at any
/// step leaves the day with its last good archive: before the <c>.next</c> file exists nothing changed, and once it exists
/// <see cref="OpenAsync"/> reads it and <see cref="OpenPreviousAsync"/> the archive it replaces, and the next replace of the day
/// completes the steps first. Two processes that replace one day at once can make one of them fail with an <see cref="IOException"/>.
/// </para>
/// <para>
/// Deleting a day renames each of its files to a hidden <c>.deleted-…</c> name, then deletes it; a reader that opened it keeps reading it, and a
/// file the operating system won't delete yet stays until <see cref="ListDaysAsync"/> finds it again. Files of a save a crash interrupted
/// (<c>.save-…</c>) are left alone, because another process might be saving: delete them when no process uses the directory.
/// </para>
/// <para>
/// A day the store doesn't have (or, for <see cref="OpenPreviousAsync"/>, a day without a previous archive) is a
/// <see cref="WhiteListFlatFileArchiveNotFoundError"/> with the requested day.
/// </para>
/// <para>
/// An <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of the directory (a full disk, a missing permission)
/// propagates after clean-up: no partial file stays, and a failed save leaves the stored archives as they were. The store holds no open
/// files between calls and is thread-safe; processes that share the directory share the archives.
/// </para>
/// </remarks>
public sealed class WhiteListFlatFileDiskArchiveStore : IWhiteListFlatFileArchiveStore
{
    private const string ArchiveExtension = ".archive";
    private const string NextExtension = ".next";
    private const string PreviousExtension = ".previous";
    private const string SavePrefix = ".save-";
    private const string TombstonePrefix = ".deleted-";

    // As the download client's work files: large enough for sequential reads, small enough to stay off the large object heap.
    private const int BufferSize = 81_920;

    private readonly string _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskArchiveStore"/> class in the default directory, a fixed folder
    /// under <see cref="Environment.SpecialFolder.LocalApplicationData"/>, without a size limit.
    /// </summary>
    /// <exception cref="InvalidOperationException">The machine has no <see cref="Environment.SpecialFolder.LocalApplicationData"/> folder.</exception>
    public WhiteListFlatFileDiskArchiveStore()
        : this(options: null) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileDiskArchiveStore"/> class.
    /// </summary>
    /// <param name="options">The store's settings, validated here (<see cref="WhiteListFlatFileDiskArchiveStoreOptions.Validate"/>) and
    /// read once; <see langword="null"/> uses the defaults.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    /// <exception cref="InvalidOperationException">No <see cref="WhiteListFlatFileDiskArchiveStoreOptions.Directory"/> is set and the
    /// machine has no <see cref="Environment.SpecialFolder.LocalApplicationData"/> folder for the default one.</exception>
    public WhiteListFlatFileDiskArchiveStore(WhiteListFlatFileDiskArchiveStoreOptions? options = null)
    {
        options?.Validate();
        _directory = options?.Directory ?? DefaultDirectory(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        MaxTotalBytes = options?.MaxTotalBytes;
    }

    /// <summary>The directory of the archives.</summary>
    internal string Directory => _directory;

    /// <summary>The size limit from the options; tests set one below the options' 1 GB minimum, to trim archives of a few bytes.</summary>
    internal long? MaxTotalBytes { get; init; }

    /// <summary>Creates a new file for a save; tests replace it to make the write fail on any operating system.</summary>
    internal Func<string, Stream> CreateFile { get; init; } = static path
        => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);

    /// <summary>Flushes a saved file to the disk; tests replace it to record the flush.</summary>
    internal Action<Stream> FlushToDisk { get; init; } = static file => ((FileStream)file).Flush(flushToDisk: true);

    /// <summary>Renames a file, failing when the destination exists; tests replace it to make a rename fail on any operating system.</summary>
    internal Action<string, string> MoveFile { get; init; } = static (source, destination) => File.Move(source, destination);

    /// <summary>Deletes a file; tests replace it to refuse a delete on any operating system.</summary>
    internal Action<string> DeleteFile { get; init; } = File.Delete;

    /// <summary>Opens a day's file for reading, or returns null when there is none; tests replace it to rename files between opens, as a
    /// replace running meanwhile would.</summary>
    internal Func<string, FileStream?> OpenFile { get; init; } = TryOpen;

    /// <inheritdoc/>
    /// <exception cref="IOException">The archive can't be written to the directory (e.g. a full disk) or <paramref name="archive"/> can't
    /// be read; no partial file stays, and the stored archives are unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write to the directory; the stored archives are unchanged.</exception>
    public Task<OpenUrzednikResult> SaveAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        if (!archive.CanRead)
            throw new ArgumentException("The stream must be readable.", nameof(archive));

        return SaveCoreAsync(DateOnly.FromDateTime(day), archive, cancellationToken);
    }

    /// <inheritdoc/>
    /// <exception cref="IOException">The archive can't be written to the directory (e.g. a full disk), <paramref name="archive"/> can't
    /// be read, or a rename fails (also when another process replaces the day at the same time); the day keeps its last good archive (see
    /// the remarks), and no partial file stays.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not write to the directory; the day keeps its last good archive.</exception>
    public Task<OpenUrzednikResult> ReplaceAsync(DateTime day, Stream archive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        if (!archive.CanRead)
            throw new ArgumentException("The stream must be readable.", nameof(archive));

        return ReplaceCoreAsync(DateOnly.FromDateTime(day), archive, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>The file is shared for reading and deleting: a delete of the day meanwhile doesn't stop the read.</remarks>
    /// <exception cref="IOException">The day's file can't be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file.</exception>
    public Task<OpenUrzednikResult<Stream>> OpenAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<Stream>>(cancellationToken);

        // A replace that a crash interrupted has the new archive under the next name until the day's next replace completes it. A replace
        // running meanwhile can move the current archive to the previous name after the first try missed the next file, and the next file
        // to the current name after the second try: trying both names twice finds the archive past one replace.
        var date = DateOnly.FromDateTime(day);
        var next = NextPath(date);
        var current = ArchivePath(date);
#pragma warning disable CA2000 // The result hands the stream to the caller, who disposes it.
        return Task.FromResult(Opened(OpenFile(next) ?? OpenFile(current) ?? OpenFile(next) ?? OpenFile(current), date));
#pragma warning restore CA2000
    }

    /// <inheritdoc/>
    /// <remarks>The file is shared for reading and deleting: a delete of the day meanwhile doesn't stop the read.</remarks>
    /// <exception cref="IOException">The day's file can't be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the day's file.</exception>
    public Task<OpenUrzednikResult<Stream>> OpenPreviousAsync(DateTime day, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<OpenUrzednikResult<Stream>>(cancellationToken);

        // While an interrupted replace has a next file, the current archive is the one it replaces (or, once renamed, the previous).
        var date = DateOnly.FromDateTime(day);
#pragma warning disable CA2000 // The result hands the stream to the caller, who disposes it.
        return Task.FromResult(Opened(File.Exists(NextPath(date))
            ? TryOpen(ArchivePath(date)) ?? TryOpen(PreviousPath(date))
            : TryOpen(PreviousPath(date)), date));
#pragma warning restore CA2000
    }

    /// <inheritdoc/>
    /// <remarks>It also deletes the hidden files of deleted days that the operating system refused to delete before.</remarks>
    /// <exception cref="IOException">The directory can't be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the directory.</exception>
    public Task<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>> ListDaysAsync(CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult<IReadOnlyList<WhiteListFlatFileArchiveInfo>>>(cancellationToken)
            : Task.FromResult(OpenUrzednikResult.Success<IReadOnlyList<WhiteListFlatFileArchiveInfo>>(List()));

    /// <inheritdoc/>
    /// <exception cref="IOException">A file of the day can't be renamed; the day stays (its previous archive may be gone).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not rename a file of the day; the day stays (its previous archive may
    /// be gone).</exception>
    public Task<OpenUrzednikResult> DeleteDayAsync(DateTime day, CancellationToken cancellationToken = default)
        => cancellationToken.IsCancellationRequested
            ? Task.FromCanceled<OpenUrzednikResult>(cancellationToken)
            : Task.FromResult(Delete(DateOnly.FromDateTime(day)));

    /// <summary>The default directory of the archives under <paramref name="localApplicationData"/>.</summary>
    /// <exception cref="InvalidOperationException"><paramref name="localApplicationData"/> is empty: the machine has no such folder.</exception>
    internal static string DefaultDirectory(string localApplicationData)
        => localApplicationData.Length == 0
            ? throw new InvalidOperationException(
                "The local application data folder isn't known on this machine; set WhiteListFlatFileDiskArchiveStoreOptions.Directory.")
            : Path.Join(localApplicationData, "OpenUrzednik", "MF.WhiteList.FlatFile", "cold");

    /// <summary>The day a file name <c>yyyyMMdd.archive</c>, <c>yyyyMMdd.next</c> or <c>yyyyMMdd.previous</c> holds.</summary>
    internal static bool TryParseName(string name, out DateOnly day)
    {
        day = default;
        if (!IsDayName(name, ArchiveExtension) && !IsDayName(name, NextExtension) && !IsDayName(name, PreviousExtension))
            return false;

        var parsed = int.TryParse(name.AsSpan(0, DayDate.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return parsed && DayDate.TryFromNumber(number, out day);
    }

    private async Task<OpenUrzednikResult> SaveCoreAsync(DateOnly day, Stream archive, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        System.IO.Directory.CreateDirectory(_directory);
        var target = ArchivePath(day);

        // A day the store has stays (also halfway through a replace): the ministry publishes one file per day, so a second save is the
        // same day again.
        if (File.Exists(target) || File.Exists(NextPath(day)))
            return OpenUrzednikResult.Success();

        try
        {
            await WriteAsync(archive, target, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException) when (File.Exists(target))
        {
            // Another process saved the day meanwhile: its file stays.
            return OpenUrzednikResult.Success();
        }

        TrimToSize(day);
        return OpenUrzednikResult.Success();
    }

    private async Task<OpenUrzednikResult> ReplaceCoreAsync(DateOnly day, Stream archive, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        System.IO.Directory.CreateDirectory(_directory);

        // A replace a crash interrupted completes first, so the archive it brought becomes this one's previous.
        CompleteReplace(day);
        await WriteAsync(archive, NextPath(day), cancellationToken).ConfigureAwait(false);
        CompleteReplace(day);
        TrimToSize(day);
        return OpenUrzednikResult.Success();
    }

    // Writes the archive under a hidden name, flushes it to the disk and renames it to the destination; a failed or cancelled write
    // leaves no file of its own.
    private async Task WriteAsync(Stream archive, string destination, CancellationToken cancellationToken)
    {
        var temporary = HiddenPath(SavePrefix);
        var moved = false;
        try
        {
            // Closed before the rename; a failure closes it before the finally block deletes it.
            using (var file = CreateFile(temporary))
            {
                await archive.CopyToAsync(file, BufferSize, cancellationToken).ConfigureAwait(false);

                // The archive reaches the disk before the rename, so a power loss never leaves a stored archive whose data the
                // operating system still held in its cache (#498, as the hot store's import).
                FlushToDisk(file);
            }

            MoveFile(temporary, destination);
            moved = true;
        }
        finally
        {
            if (!moved)
                TryDelete(temporary);
        }
    }

    // The steps of a replace after its new archive is the next file: the old previous goes, the current becomes the previous and the
    // next the current. Each step leaves the day readable (the class remarks).
    private void CompleteReplace(DateOnly day)
    {
        var next = NextPath(day);
        if (!File.Exists(next))
            return;

        var current = ArchivePath(day);
        if (File.Exists(current))
        {
            var previous = PreviousPath(day);
            Discard(previous);
            MoveFile(current, previous);
        }

        MoveFile(next, current);
    }

    // Deletes the oldest archives, never the one just saved, until the rest fit in MaxTotalBytes.
    private void TrimToSize(DateOnly saved)
    {
        var maxTotalBytes = MaxTotalBytes;
        if (maxTotalBytes is null)
            return;

        var archives = List();
        long total = 0;
        foreach (var archive in archives)
            total += archive.Length;

        foreach (var archive in archives)
        {
            if (total <= maxTotalBytes.Value)
                break;

            var day = DateOnly.FromDateTime(archive.Date);
            if (day.DayNumber == saved.DayNumber)
                continue;

            // An archive another process deleted meanwhile no longer counts either.
            Delete(day);
            total -= archive.Length;
        }
    }

    // Sorted by day whatever order the file system lists the files in (NTFS sorts names, ext4 doesn't): the sorted list orders them
    // as they come, so no sort step depends on the file system to be tested.
    private List<WhiteListFlatFileArchiveInfo> List()
    {
        // Each day's length is that of all its files: the archive, a previous one and the next one of an interrupted replace.
        var lengths = new SortedList<DateTime, long>();
        if (System.IO.Directory.Exists(_directory))
        {
            DateOnly day;
            foreach (var file in new DirectoryInfo(_directory).EnumerateFiles())
            {
                var name = file.Name;
                if (name.StartsWith(TombstonePrefix, StringComparison.Ordinal))
                {
                    TryDelete(file.FullName);
                }
                else if (TryParseName(name, out day))
                {
                    var date = day.ToPublicDate();
                    lengths.TryGetValue(date, out var length);
                    lengths[date] = length + file.Length;
                }
            }
        }

        var archives = new List<WhiteListFlatFileArchiveInfo>(lengths.Count);
        foreach (var entry in lengths)
            archives.Add(new WhiteListFlatFileArchiveInfo(entry.Key, entry.Value));
        return archives;
    }

    // Discards the day's files, the previous archive first and the next one of an interrupted replace last, so a day a failure
    // interrupts keeps a readable archive.
    private OpenUrzednikResult Delete(DateOnly day)
    {
        var found = Discard(PreviousPath(day));
        found = Discard(ArchivePath(day)) || found;
        found = Discard(NextPath(day)) || found;
        return found ? OpenUrzednikResult.Success() : NotFound(day);
    }

    // Renames a file to a hidden name and deletes it; false when there is no such file.
    private bool Discard(string path)
    {
        var tombstone = HiddenPath(TombstonePrefix);
        try
        {
            MoveFile(path, tombstone);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            return false;
        }

        TryDelete(tombstone);
        return true;
    }

    // A file that can't be deleted now is left: a later list deletes a deleted day's hidden file.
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

    private static bool IsNotFound(IOException exception) => exception is FileNotFoundException or DirectoryNotFoundException;

    private static bool IsDayName(string name, string extension)
        => name.Length == DayDate.Length + extension.Length && name.EndsWith(extension, StringComparison.Ordinal);

    // The file, shared for reading and deleting, or null when there is none. The result hands the stream to the caller. The catch
    // block returns nothing of its own: a `return null` there would be an equivalent block-removal mutant (ADR-0028).
    private static FileStream? TryOpen(string path)
    {
        FileStream? stream = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (IOException exception) when (IsNotFound(exception))
        {
            // No such file: null.
        }

        return stream;
    }

    private static OpenUrzednikResult<Stream> Opened(Stream? stream, DateOnly day)
        => stream is null ? OpenUrzednikResult.Failure<Stream>(NotFound(day)) : OpenUrzednikResult.Success(stream);

    private string ArchivePath(DateOnly day) => DayPath(day, ArchiveExtension);

    private string NextPath(DateOnly day) => DayPath(day, NextExtension);

    private string PreviousPath(DateOnly day) => DayPath(day, PreviousExtension);

    private string DayPath(DateOnly day, string extension) => Path.Join(_directory, day.ToString(DayDate.Format, CultureInfo.InvariantCulture) + extension);

    private string HiddenPath(string prefix) => Path.Join(_directory, prefix + Guid.NewGuid().ToString("N") + ArchiveExtension);

    private static WhiteListFlatFileArchiveNotFoundError NotFound(DateOnly day)
        => new("The archive store doesn't have the flat file of the requested day.", day.ToPublicDate());
}
