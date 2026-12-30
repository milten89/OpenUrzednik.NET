using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// One verified, decoded day of the flat file (ADR-0027): its date, number of rounds and masks, and both sorted lists of hashes in
/// the library's working file, read through <see cref="OpenActive"/> and <see cref="OpenExempt"/>. Only the library creates it, after
/// checking the file. Disposing the day deletes the working file.
/// </summary>
/// <remarks>
/// A store's import gets the day and copies what it needs through the readers; the hashes come in the file's sorted order. The day
/// holds no NIP, account or hex text, and its masks aren't personal data.
/// <see cref="WhiteListFlatFileDiskStore"/> takes the working file over instead of copying it (a rename): the day then reads the stored
/// file, disposing it leaves that file alone, and a later import of the same day into another store copies the stored file.
/// <see cref="WhiteListFlatFileRefresher"/>'s last resort for a day the ministry no longer keeps (#553) gives the built-in hot stores
/// a day with damaged blocks in its lists, whose readers return those blocks' bytes as they are; no other store ever gets one.
/// </remarks>
public sealed class WhiteListFlatFileDay : IDisposable
{
    private readonly BinaryDayLayout _layout;
    private readonly object _sync = new();
    private volatile string _path;
    private bool _owned = true;
    private bool _disposed;

    internal WhiteListFlatFileDay(string path, BinaryDayInfo info)
    {
        _path = path;
        _layout = info.Layout;
        Date = info.Date.ToPublicDate();
        TransformationCount = info.TransformationCount;
        Masks = info.Masks;
        ActiveCount = info.ActiveCount;
        ExemptCount = info.ExemptCount;
        Info = new WhiteListFlatFileDayInfo(Date, TransformationCount, Masks, ActiveCount, ExemptCount);
        DamagedBlocks = info.DamagedBlocks;
        ActiveDamage = Runs(DamagedBlocks, BinaryDayFormat.ActiveListOffset, ActiveCount);
        ExemptDamage = Runs(DamagedBlocks, _layout.ExemptListOffset, ExemptCount);
    }

    /// <summary>Gets the day of the file (midnight, <see cref="DateTimeKind.Unspecified"/>), the date every hash of it includes.</summary>
    public DateTime Date { get; }

    /// <summary>Gets the number of SHA-512 rounds of each hash chain (<c>liczbaTransformacji</c>), 5,000 in the files so far.</summary>
    public int TransformationCount { get; }

    /// <summary>
    /// Gets the masks of virtual accounts (<c>maski</c>): 26 characters each, digits (the bank's number), <c>X</c> and <c>Y</c>.
    /// They aren't personal data.
    /// </summary>
    public IReadOnlyList<string> Masks { get; }

    /// <summary>Gets the number of hashes of active VAT taxpayers (<c>skrotyPodatnikowCzynnych</c>).</summary>
    public long ActiveCount { get; }

    /// <summary>Gets the number of hashes of VAT taxpayers exempt from VAT (<c>skrotyPodatnikowZwolnionych</c>).</summary>
    public long ExemptCount { get; }

    /// <summary>
    /// Gets what a hot store keeps with the day besides its hashes: the date, the number of rounds, the masks and the counts above, as
    /// <see cref="IWhiteListFlatFileStore.GetDayAsync"/> returns them. The same instance on every call.
    /// </summary>
    public WhiteListFlatFileDayInfo Info { get; }

    /// <summary>
    /// Opens a reader of the hashes of active taxpayers, in their sorted order, from <paramref name="startIndex"/>. The file is opened
    /// on the first read.
    /// </summary>
    /// <param name="startIndex">The position of the first hash to read, from 0 to <see cref="ActiveCount"/> (the end).</param>
    /// <returns>A new, independent reader; dispose it after use.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is negative or greater than <see cref="ActiveCount"/>.</exception>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    public WhiteListFlatFileHashReader OpenActive(long startIndex = 0) => Open(BinaryDayFormat.ActiveListOffset, ActiveCount, startIndex);

    /// <summary>
    /// Opens a reader of the hashes of exempt taxpayers, in their sorted order, from <paramref name="startIndex"/>. The file is opened
    /// on the first read.
    /// </summary>
    /// <param name="startIndex">The position of the first hash to read, from 0 to <see cref="ExemptCount"/> (the end).</param>
    /// <returns>A new, independent reader; dispose it after use.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startIndex"/> is negative or greater than <see cref="ExemptCount"/>.</exception>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    public WhiteListFlatFileHashReader OpenExempt(long startIndex = 0) => Open(_layout.ExemptListOffset, ExemptCount, startIndex);

    /// <summary>
    /// Deletes the working file. A reader still open keeps reading what it has; a file the operating system won't delete yet stays in the
    /// work directory, which the library cleans later. Calling it again does nothing.
    /// </summary>
    public void Dispose()
    {
        string path;
        lock (_sync)
        {
            _disposed = true;

            // A file a store took over is the store's.
            if (!_owned)
                return;
            path = _path;
        }

        // Dispose doesn't throw (CA1065): a file in use or a lost permission leaves the file for a later clean-up of the work directory.
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left for a later clean-up of the work directory (see above).
        }
        catch (UnauthorizedAccessException)
        {
            // Left for a later clean-up of the work directory (see above).
        }
    }

    /// <summary>Gets the path of the day's file now: the working file, or the file a store moved it to.</summary>
    internal string CurrentPath => _path;

    /// <summary>
    /// Gets the blocks of the lists and the indexes that don't match the block table, in ascending order, for a day the refresher opened
    /// with its damaged blocks (#553); empty for a day checked in full, the only kind a store outside the library ever gets.
    /// </summary>
    internal long[] DamagedBlocks { get; }

    /// <summary>Gets the runs of active hashes that lie in <see cref="DamagedBlocks"/>, in ascending order; empty when there are none.</summary>
    internal DamagedRun[] ActiveDamage { get; }

    /// <summary>Gets the runs of exempt hashes that lie in <see cref="DamagedBlocks"/>, in ascending order; empty when there are none.</summary>
    internal DamagedRun[] ExemptDamage { get; }

    /// <summary>
    /// Moves the day's own file to <paramref name="destination"/> with <paramref name="move"/>, which fails when the destination exists (a rename on one volume; the operating system copies across volumes)
    /// and reads from there; the day still owns it. Readers already open keep reading the file they opened.
    /// </summary>
    /// <returns><see langword="false"/> when a store already took the file over: copy it from <see cref="CurrentPath"/> instead.</returns>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    /// <exception cref="IOException">The file can't be moved; it stays where it was.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not move the file.</exception>
    internal bool TryMoveTo(string destination, Action<string, string> move)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            if (!_owned)
                return false;

            move(_path, destination);
            _path = destination;
            return true;
        }
    }

    /// <summary>
    /// Hands the day's file, now at <paramref name="storedPath"/>, over to a store: the day reads it from there, and disposing the day
    /// no longer deletes it.
    /// </summary>
    internal void Release(string storedPath)
    {
        lock (_sync)
        {
            _path = storedPath;
            _owned = false;
        }
    }

    /// <summary>Throws when the day was disposed; a store calls it before it decides whether it needs the day at all.</summary>
    /// <exception cref="ObjectDisposedException">The day was disposed.</exception>
    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private WhiteListFlatFileHashReader Open(long listOffset, long count, long startIndex)
    {
        ThrowIfDisposed();
        if (startIndex < 0 || startIndex > count)
            throw new ArgumentOutOfRangeException(nameof(startIndex), startIndex, "The start index must be between 0 and the list's count.");

        return new WhiteListFlatFileHashReader(_path, listOffset, count, startIndex);
    }

    // The hashes of the list at `listOffset` that lie in the damaged blocks, one run per stretch of consecutive damaged blocks. A hash
    // never spans two blocks: a block holds 64 whole hashes, and both lists start at a multiple of a hash's 64 bytes.
    private static DamagedRun[] Runs(long[] damagedBlocks, long listOffset, long count)
    {
        if (damagedBlocks.Length == 0)
            return Array.Empty<DamagedRun>();

        var listEnd = listOffset + (count * WhiteListFlatFileHash.Size);
        var runs = new List<DamagedRun>();
        foreach (var block in damagedBlocks)
        {
            var blockOffset = BlockTable.Offset(block);
            var start = Math.Max(blockOffset, listOffset);
            var end = Math.Min(blockOffset + BinaryDayFormat.BlockSize, listEnd);
            if (start >= end)
                continue;

            var first = (start - listOffset) / WhiteListFlatFileHash.Size;
            var hashes = (end - start) / WhiteListFlatFileHash.Size;
            var last = runs.Count - 1;
            if (last >= 0 && runs[last].Start + runs[last].Count == first)
                runs[last] = new DamagedRun(runs[last].Start, runs[last].Count + hashes, runs[last].Offset);
            else
                runs.Add(new DamagedRun(first, hashes, blockOffset));
        }

        return runs.ToArray();
    }

    /// <summary>
    /// A run of a list's hashes that lie in damaged blocks (#553): their positions in the list and the offset of the first damaged block
    /// they lie in.
    /// </summary>
    internal readonly struct DamagedRun(long start, long count, long offset)
    {
        /// <summary>Gets the position in its list of the run's first hash.</summary>
        internal long Start { get; } = start;

        /// <summary>Gets the number of hashes in the run.</summary>
        internal long Count { get; } = count;

        /// <summary>Gets the offset in the day file of the run's first damaged block.</summary>
        internal long Offset { get; } = offset;
    }
}
