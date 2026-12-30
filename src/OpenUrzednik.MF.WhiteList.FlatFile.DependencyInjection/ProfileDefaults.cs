namespace OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection;

/// <summary>
/// What a <see cref="WhiteListFlatFileProfile"/> sets in a store this package builds (ADR-0027, Performance profiles): the store takes
/// no <see cref="WhiteListFlatFileOptions"/>, so its builder applies the profile. The flat-file package's own components read their
/// presets from the options they take.
/// </summary>
internal static class ProfileDefaults
{
    /// <summary>
    /// How the disk store reads a day file: <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/> when the app set it, else
    /// <see cref="WhiteListFlatFileReadMethod.RandomAccess"/> with <see cref="WhiteListFlatFileProfile.Memory"/> and
    /// <see cref="WhiteListFlatFileReadMethod.MemoryMapped"/> with the other profiles. The registration writes the result into the hot
    /// store's options before it builds the store.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="diskOptions">The store's options.</param>
    internal static WhiteListFlatFileReadMethod ReadMethod(WhiteListFlatFileOptions options, WhiteListFlatFileDiskStoreOptions diskOptions)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = diskOptions.ReadMethod;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        return options.Profile == WhiteListFlatFileProfile.Memory ? WhiteListFlatFileReadMethod.RandomAccess : WhiteListFlatFileReadMethod.MemoryMapped;
    }
}
