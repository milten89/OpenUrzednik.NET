using System.Globalization;

namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Settings of <see cref="WhiteListFlatFileDiskArchiveStore"/>. Every property is optional; with none set, the defaults below apply.
/// </summary>
/// <remarks>Minor versions may add options; each new one is optional and keeps today's behaviour when unset (ADR-0029).</remarks>
public sealed class WhiteListFlatFileDiskArchiveStoreOptions
{
    // The smallest MaxTotalBytes, 1 GB: about four archives of December 2026 (ADR-0027).
    private const long MinMaxTotalBytes = 1_000_000_000;

    /// <summary>
    /// The directory of the archives (about 240 MB per day in December 2026), created on the first save. When set, it must be a rooted
    /// path (not empty or white space). When <see langword="null"/>, a fixed folder under
    /// <see cref="Environment.SpecialFolder.LocalApplicationData"/> is used, never the temp folder. Give each archive store a directory
    /// of its own (the cold cache and the ministry's originals): a day's files in its directory are named by the day, its archive
    /// (<c>yyyyMMdd.archive</c>), the previous archive a replace keeps (<c>yyyyMMdd.previous</c>) and, while a replace runs or after a
    /// crash interrupted one, the new archive (<c>yyyyMMdd.next</c>).
    /// </summary>
    public string? Directory { get; set; }

    /// <summary>
    /// The most bytes the archives may take together, enforced after each save and replace: the oldest days are deleted first, never
    /// the one just saved. A day's previous archive counts toward the limit and is deleted with its day. When <see langword="null"/> (the default), there is no size limit; the refresher's
    /// <see cref="WhiteListFlatFileOptions.ColdCacheMaxFiles"/> still limits the number of archives. At least 1 GB
    /// (1,000,000,000 bytes, about four archives of December 2026).
    /// </summary>
    public long? MaxTotalBytes { get; set; }

    /// <summary>
    /// Checks the values the store would reject, e.g. to fail at startup.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="Directory"/> is empty or not a rooted path, or <see cref="MaxTotalBytes"/> is less
    /// than 1 GB (1,000,000,000 bytes).</exception>
    public void Validate()
    {
        var directory = Directory;
        if (directory is not null && (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory)))
            throw new ArgumentException("Invalid MF White List flat file disk archive store directory: it must be a rooted path.", nameof(Directory));

        var maxTotalBytes = MaxTotalBytes;
        if (maxTotalBytes < MinMaxTotalBytes)
        {
            throw new ArgumentException(
                $"Invalid MF White List flat file disk archive store size limit: {maxTotalBytes.Value.ToString(CultureInfo.InvariantCulture)} bytes. It must be at least 1 GB ({MinMaxTotalBytes.ToString(CultureInfo.InvariantCulture)} bytes).",
                nameof(MaxTotalBytes));
        }
    }
}
