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
    /// can serve its own check. The check of a binary day file runs its structural checks on a second thread
    /// (<see cref="WhiteListFlatFileOptions.ValidatorSecondThread"/>).
    /// </summary>
    Balanced = 0,

    /// <summary>
    /// For a small container or a low memory limit: no extra threads. A check's mask candidates run on the calling thread, as in
    /// <see cref="Balanced"/>, and the check of a binary day file runs on one thread. This profile doesn't switch the disk store yet: the store takes no <see cref="WhiteListFlatFileOptions"/>,
    /// so an app that builds the store sets <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/> to
    /// <see cref="WhiteListFlatFileReadMethod.RandomAccess"/> itself, until a builder of the store uses the profile. Reading with file
    /// reads makes the working set a fraction of a mapped store's.
    /// </summary>
    Memory = 1,

    /// <summary>
    /// For an app that waits on one check at a time: a check's mask candidates are spread over the cores
    /// (<see cref="WhiteListFlatFileOptions.MaxMaskCandidateThreads"/>), which cuts one check's latency but lowers the checks per
    /// second when every core is busy. The check of a binary day file runs its structural checks on a second thread, as in
    /// <see cref="Balanced"/>. On a machine with at least three logical processors the download client, given these options,
    /// also decodes each archive of a refresh through a pipeline (<see cref="WhiteListFlatFileOptions.DecodeMethod"/>): one thread of
    /// its own and 8 MiB of buffers for the length of the decode.
    /// </summary>
    Speed = 2,
}
