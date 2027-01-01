namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// Where a refresh, a restore or a repair of <see cref="WhiteListFlatFileRefresher"/> took the day from (ADR-0027); the refresher's span
/// tags the same with <c>mf_white_list_flat_file.source</c> (<c>hot_store</c>, <c>archive</c>, <c>download</c>, <c>previous_archive</c>,
/// <c>ministry_archive</c>).
/// </summary>
public enum WhiteListFlatFileRefreshSource
{
    /// <summary>The hot store had the day: nothing was imported. Never the source of a repair.</summary>
    HotStore = 0,

    /// <summary>The day was restored from its archive in the archive store.</summary>
    Archive = 1,

    /// <summary>
    /// The day was downloaded from the ministry: it wasn't in the archive store, or its stored archive failed its check and the download
    /// replaced it (<see cref="WhiteListFlatFileRefreshResult.ReplacedDamagedArchive"/>).
    /// </summary>
    Download = 2,

    /// <summary>
    /// The day's stored archive failed its check and the day was restored from the day's previous archive
    /// (<see cref="IWhiteListFlatFileArchiveStore.OpenPreviousAsync"/>), as <see cref="WhiteListFlatFileOptions.DamagedArchive"/> says.
    /// </summary>
    PreviousArchive = 3,

    /// <summary>
    /// The day's stored archive failed its check, no download restored the day (none was tried, or it failed) and its previous archive
    /// was missing, couldn't be opened or failed its check too, so the day was restored from its original <c>.7z</c> in the ministry
    /// archive store, checked in full (#628). With <see cref="WhiteListFlatFileDamagedArchive.Redownload"/> the original's encoding
    /// replaced the damaged archive (<see cref="WhiteListFlatFileRefreshResult.ReplacedDamagedArchive"/>); with
    /// <see cref="WhiteListFlatFileDamagedArchive.KeepPrevious"/> no archive store changed.
    /// </summary>
    MinistryArchive = 4,
}
