namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// What each <see cref="WhiteListFlatFileProfile"/> sets (ADR-0027, Performance profiles): one method per option a profile presets,
/// which returns the option's value when the app set it and the profile's default otherwise. The components read their settings
/// here, so the presets live in one place; each issue that adds an option a profile sets (the disk store's read method, the
/// validator's thread, the refresh pipeline) adds its method.
/// </summary>
internal static class ProfileDefaults
{
    /// <summary>
    /// The most threads one check's mask candidates run on: <see cref="WhiteListFlatFileOptions.MaskCandidateParallelism"/> when set,
    /// else <paramref name="processorCount"/> with <see cref="WhiteListFlatFileProfile.Speed"/> and 1 with the other profiles.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="processorCount">The logical processors of the process (<see cref="Environment.ProcessorCount"/>).</param>
    internal static int MaskCandidateParallelism(WhiteListFlatFileOptions options, int processorCount)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = options.MaskCandidateParallelism;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        return options.Profile == WhiteListFlatFileProfile.Speed ? processorCount : 1;
    }
}
