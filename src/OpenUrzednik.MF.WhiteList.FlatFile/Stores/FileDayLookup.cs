using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/>: one stored day file, read with one of the store's read methods
/// (<see cref="WhiteListFlatFileReadMethod"/>; ADR-0027). The store's file rules (the first check, the lease, the identity of the file)
/// don't depend on the method, so <see cref="DayDirectory"/> works with this type.
/// </summary>
/// <param name="info">The day's info.</param>
internal abstract class FileDayLookup(WhiteListFlatFileDayInfo info) : DayLookup(info)
{
    /// <summary>The file's length in bytes when it was opened.</summary>
    internal abstract long FileLength { get; }

    /// <summary>The file's last write time (UTC), read when it was opened.</summary>
    internal abstract DateTime LastWriteTimeUtc { get; }

    /// <summary>A read-only stream over the whole file, from its first byte, for the store's check of the file; dispose it before the lookup.</summary>
    internal abstract Stream OpenRead();

    /// <summary>
    /// Opens the day file at <paramref name="path"/> with <paramref name="readMethod"/> and reads its info.
    /// </summary>
    /// <param name="readMethod">A defined value (the store's options are validated).</param>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or the error of a file that doesn't fit its header (<see cref="MappedDayLookup.Open(string, DateOnly)"/>).</returns>
    /// <exception cref="IOException">The file can't be opened or mapped (<see cref="FileNotFoundException"/> when it is gone).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<FileDayLookup> Open(WhiteListFlatFileReadMethod readMethod, string path, DateOnly day)
    {
        if (readMethod == WhiteListFlatFileReadMethod.RandomAccess)
            return Upcast(RandomAccessDayLookup.Open(path, day));

        return Upcast(MappedDayLookup.Open(path, day));
    }

    private static OpenUrzednikResult<FileDayLookup> Upcast<T>(OpenUrzednikResult<T> opened)
        where T : FileDayLookup
        => opened.IsSuccess ? new(opened.Value) : OpenUrzednikResult.Failure<FileDayLookup>(opened.Errors);
}
