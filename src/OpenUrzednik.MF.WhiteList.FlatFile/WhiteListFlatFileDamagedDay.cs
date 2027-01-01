namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What <see cref="WhiteListFlatFileDiskStore"/> does with a stored day file that fails its check (ADR-0027): the store checks the
/// header, the block table and the masks once per process, the first time it maps the day, and each 4 KiB block the first time a lookup
/// reads it (#506); the call that finds the damage returns the check's <see cref="Core.Errors.IntegrityCheckFailedError"/> in every
/// case (<see cref="WhiteListFlatFileBlockDamagedError"/> for a damaged block). A prefix index that a lookup finds not to fit its list
/// (<see cref="WhiteListFlatFileHeaderInvalidError"/>, #560) is handled as a damaged block is.
/// </summary>
public enum WhiteListFlatFileDamagedDay
{
    /// <summary>
    /// The file stays where it is (the default). A damaged block or index entry fails only the lookups that read it: the others, and
    /// <see cref="WhiteListFlatFileDiskStore.GetDayAsync"/>, still answer from the day. A day that <see cref="WhiteListFlatFileRefresher"/>
    /// imports from a damaged archive as a last resort (#553) is stored with its damaged blocks, which the lookups then find. A day whose opening failed (its header, its table
    /// or its masks) returns the same error for later calls without checking the file again, until the file changes (its length or last
    /// write time): a replaced file is checked again. A good copy restored with the damaged file's
    /// length and last write time is checked again after <see cref="WhiteListFlatFileDiskStore.ImportAsync"/>,
    /// <see cref="WhiteListFlatFileDiskStore.ReplaceAsync"/> or <see cref="WhiteListFlatFileDiskStore.DeleteDayAsync"/> of the day, or in a
    /// new store (a restart). Only with this value the store also raises <see cref="WhiteListFlatFileDiskStore.DayDamaged"/>, so that the
    /// app or the hosting package can repair the day (<see cref="WhiteListFlatFileRefresher.RepairAsync"/>, #554).
    /// </summary>
    Keep = 0,

    /// <summary>
    /// The day is deleted, as <see cref="WhiteListFlatFileDiskStore.DeleteDayAsync"/> deletes it, also when only one block or index
    /// entry is damaged:
    /// the lookup that finds it returns the error, then the day is gone. The import of a day that <see cref="WhiteListFlatFileRefresher"/>
    /// opened from a damaged archive as a last resort (#553) returns <see cref="WhiteListFlatFileBlockDamagedError"/> instead, so the
    /// refresher doesn't import it again and again. Later calls for the day return
    /// <see cref="WhiteListFlatFileDayNotFoundError"/>, so the day can be imported again. A rename the file system refuses propagates
    /// and leaves the file; the next call for the day tries only the rename again, without checking the file again.
    /// </summary>
    Remove = 1,

    /// <summary>
    /// The file is renamed to a hidden <c>.damaged-yyyyMMdd-…</c> name in the same directory, also when only one block or index
    /// entry is damaged, and kept for inspection: the store never
    /// lists, reads or deletes it, so it stays until the app deletes it. The import of a day that <see cref="WhiteListFlatFileRefresher"/>
    /// opened from a damaged archive as a last resort (#553) returns <see cref="WhiteListFlatFileBlockDamagedError"/> instead, so no
    /// copy of it piles up. Later calls for the day return
    /// <see cref="WhiteListFlatFileDayNotFoundError"/>, so the day can be imported again. A rename the file system refuses propagates
    /// and leaves the file; the next call for the day tries only the rename again, without checking the file again.
    /// </summary>
    Quarantine = 2,
}
