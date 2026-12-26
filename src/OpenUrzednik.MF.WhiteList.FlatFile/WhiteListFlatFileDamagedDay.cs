namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What <see cref="WhiteListFlatFileDiskStore"/> does with a stored day file that fails its check (ADR-0027): the store checks each file
/// in full once per process, the first time it maps it, and the call that finds the damage returns the check's
/// <see cref="Core.Errors.IntegrityCheckFailedError"/> in every case.
/// </summary>
public enum WhiteListFlatFileDamagedDay
{
    /// <summary>
    /// The file stays where it is (the default). Later calls for the day return the same error without checking the file again, until
    /// the file changes (its length or last write time): a replaced file is checked again. A good copy restored with the damaged file's
    /// length and last write time is checked again after <see cref="WhiteListFlatFileDiskStore.ImportAsync"/> or
    /// <see cref="WhiteListFlatFileDiskStore.DeleteDayAsync"/> of the day, or in a new store (a restart).
    /// </summary>
    Keep = 0,

    /// <summary>
    /// The day is deleted, as <see cref="WhiteListFlatFileDiskStore.DeleteDayAsync"/> deletes it. Later calls for the day return
    /// <see cref="WhiteListFlatFileDayNotFoundError"/>, so the day can be imported again. A rename the file system refuses propagates
    /// and leaves the file; the next call for the day tries only the rename again, without checking the file again.
    /// </summary>
    Remove = 1,

    /// <summary>
    /// The file is renamed to a hidden <c>.damaged-yyyyMMdd-…</c> name in the same directory and kept for inspection: the store never
    /// lists, reads or deletes it, so it stays until the app deletes it. Later calls for the day return
    /// <see cref="WhiteListFlatFileDayNotFoundError"/>, so the day can be imported again. A rename the file system refuses propagates
    /// and leaves the file; the next call for the day tries only the rename again, without checking the file again.
    /// </summary>
    Quarantine = 2,
}
