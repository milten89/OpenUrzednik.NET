namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// The performance profile of the flat file (ADR-0027, <see cref="WhiteListFlatFileOptions.Profile"/>): a preset of the few options
/// where speed costs memory or threads. Each of those options stays settable on its own, and a value set there wins over the profile.
/// Every other step runs the same code in every profile. Minor versions may add values.
/// </summary>
public enum WhiteListFlatFileProfile
{
    /// <summary>
    /// The default, for a server that runs many checks at once: a check's mask candidates run on the calling thread, so every core
    /// can serve its own check.
    /// </summary>
    Balanced = 0,

    /// <summary>
    /// For a small container or a low memory limit: no extra threads. A check's mask candidates run on the calling thread, as in
    /// <see cref="Balanced"/>, and the disk store reads day files with file reads instead of mapping them
    /// (<see cref="WhiteListFlatFileReadMethod.RandomAccess"/>, set where the store is built from these options:
    /// <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/>), so the working set is a fraction of a mapped store's.
    /// </summary>
    Memory = 1,

    /// <summary>
    /// For an app that waits on one check at a time: a check's mask candidates are spread over the cores
    /// (<see cref="WhiteListFlatFileOptions.MaxMaskCandidateThreads"/>), which cuts one check's latency but lowers the checks per
    /// second when every core is busy.
    /// </summary>
    Speed = 2,
}
