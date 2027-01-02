namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Settings of <see cref="WhiteListFlatFileDiskStore"/>. Every property is optional; with none set, the defaults below apply.
/// </summary>
/// <remarks>Minor versions may add options; each new one is optional and keeps today's behaviour when unset (ADR-0029).</remarks>
public sealed class WhiteListFlatFileDiskStoreOptions
{
    /// <summary>
    /// The directory of the stored days (about 240 MB per day in December 2026), created on the first import. When set, it must be a
    /// rooted path (not empty or white space) on a local disk: the store maps its files into memory, or reads them with file reads. When <see langword="null"/>, a
    /// fixed folder under <see cref="Environment.SpecialFolder.LocalApplicationData"/> is used. Processes that share the directory share
    /// the days.
    /// </summary>
    public string? Directory { get; set; }

    /// <summary>
    /// What the store does with a stored day file that fails its check, which runs once per process when the store first maps the day
    /// (the header, the block table, the masks) and for each 4 KiB block the first time a lookup reads it, or whose prefix index a lookup
    /// finds not to fit its list (<see cref="WhiteListFlatFileHeaderInvalidError"/>, #560):
    /// <see cref="WhiteListFlatFileDamagedDay.Keep"/> (the default) keeps it, <see cref="WhiteListFlatFileDamagedDay.Remove"/> deletes the
    /// day and <see cref="WhiteListFlatFileDamagedDay.Quarantine"/> renames the file to a hidden <c>.damaged-…</c> name, which stays in
    /// the directory until the app deletes it. A kept file with a damaged block or index entry fails only the
    /// lookups that read it. A kept file whose opening failed answers with the same error until its length or last write time changes; a
    /// good copy restored with the damaged file's length and last write time is checked again after
    /// <see cref="WhiteListFlatFileDiskStore.ImportAsync"/>, <see cref="WhiteListFlatFileDiskStore.ReplaceAsync"/> or
    /// <see cref="WhiteListFlatFileDiskStore.DeleteDayAsync"/> of the day, or in a new store (a restart).
    /// </summary>
    public WhiteListFlatFileDamagedDay DamagedDay { get; set; }

    /// <summary>
    /// How the store reads a day file for lookups: <see cref="WhiteListFlatFileReadMethod.MemoryMapped"/> maps it,
    /// <see cref="WhiteListFlatFileReadMethod.RandomAccess"/> reads it with file reads and keeps the prefix indexes in memory. When
    /// <see langword="null"/> (the default), the store maps the file. With a profile, <see langword="null"/> means the read method of the
    /// app's profile, which the dependency injection package sets when it builds the store from the flat-file options: the
    /// <see cref="WhiteListFlatFileProfile.Memory"/> profile reads with file reads and the others map. A value set here wins over the
    /// profile (ADR-0027).
    /// </summary>
    public WhiteListFlatFileReadMethod? ReadMethod { get; set; }

    /// <summary>
    /// Checks the values the store would reject, e.g. to fail at startup.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="Directory"/> is empty or not a rooted path.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="DamagedDay"/>, or <see cref="ReadMethod"/> when set, isn't a defined
    /// value.</exception>
    public void Validate()
    {
        var directory = Directory;
        if (directory is not null && (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory)))
            throw new ArgumentException("Invalid MF White List flat file disk store directory: it must be a rooted path.", nameof(Directory));
        if (!Enum.IsDefined(DamagedDay))
            throw new ArgumentOutOfRangeException(nameof(DamagedDay), DamagedDay, "Invalid MF White List flat file disk store damaged-day handling.");

        // A local, not a pattern variable in the condition: Stryker's mutants of the condition would leave it unassigned (ADR-0028).
        var readMethod = ReadMethod;
        if (readMethod.HasValue && !Enum.IsDefined(readMethod.Value))
            throw new ArgumentOutOfRangeException(nameof(ReadMethod), readMethod.Value, "Invalid MF White List flat file disk store read method.");
    }
}
