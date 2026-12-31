namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What <see cref="WhiteListFlatFileRefresher"/> does when a day's archive in the archive store fails its check while the refresher
/// restores the day (ADR-0027): the archive format doesn't recognize it (a <see cref="Core.Errors.SerializationError"/>) or the download
/// client's check of it fails (an <see cref="Core.Errors.IntegrityCheckFailedError"/>). The refresher never deletes an archive before a
/// verified replacement is in place.
/// </summary>
public enum WhiteListFlatFileDamagedArchive
{
    /// <summary>
    /// The day is downloaded again and checked (the default): the new archive replaces the damaged one, which the store keeps as the day's
    /// previous archive (<see cref="IWhiteListFlatFileArchiveStore.ReplaceAsync"/>), and the day is imported from the download. When
    /// the download fails (the ministry keeps the last 30 days, and its server can fail), the stored archive stays as it is, and a
    /// previous archive of the day that passes its check is restored instead; without one, the refresh returns the damaged archive's
    /// error followed by the download's errors, unless <see cref="WhiteListFlatFileRefresher"/>'s last resort for a day more than 30 days
    /// back applies (its remarks, #553). The next refresh tries again.
    /// </summary>
    Redownload = 0,

    /// <summary>
    /// Nothing is downloaded: a previous archive of the day that passes its check is restored instead
    /// (<see cref="IWhiteListFlatFileArchiveStore.OpenPreviousAsync"/>); without one, the refresh returns the damaged archive's errors.
    /// The store keeps every archive.
    /// </summary>
    KeepPrevious = 1,
}
