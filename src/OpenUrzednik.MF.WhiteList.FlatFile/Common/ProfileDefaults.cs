namespace OpenUrzednik.MF.WhiteList.FlatFile.Common;

/// <summary>
/// What each <see cref="WhiteListFlatFileProfile"/> sets (ADR-0027, Performance profiles): one method per option a profile presets,
/// which returns the option's value when the app set it and the profile's default otherwise. The components read their settings
/// here, so the presets live in one place; each issue that adds an option a profile sets (the disk store's read method, the
/// validator's thread, the refresh pipeline) adds its method.
/// </summary>
internal static class ProfileDefaults
{
    /// <summary>The fewest logical processors with which the validator's second thread is a profile's default.</summary>
    internal const int MinProcessorsForValidatorSecondThread = 3;

    /// <summary>
    /// The most threads one check's mask candidates run on: <see cref="WhiteListFlatFileOptions.MaxMaskCandidateThreads"/> when set,
    /// else <paramref name="processorCount"/> with <see cref="WhiteListFlatFileProfile.Speed"/> and 1 with the other profiles.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="processorCount">The logical processors of the process (<see cref="Environment.ProcessorCount"/>).</param>
    internal static int MaxMaskCandidateThreads(WhiteListFlatFileOptions options, int processorCount)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = options.MaxMaskCandidateThreads;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        return options.Profile == WhiteListFlatFileProfile.Speed ? processorCount : 1;
    }

    /// <summary>
    /// Whether the binary day file's check runs its structural checks (order, indexes, masks) on a second thread while the checksums
    /// run: <see cref="WhiteListFlatFileOptions.ValidatorSecondThread"/> when set, else <see langword="false"/> with
    /// <see cref="WhiteListFlatFileProfile.Memory"/> and <see langword="true"/> with the other profiles, except that fewer than
    /// <see cref="MinProcessorsForValidatorSecondThread"/> logical processors leave the check on one thread: a second thread has no
    /// core of its own to run on there.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="processorCount">The logical processors of the process (<see cref="Environment.ProcessorCount"/>).</param>
    internal static bool ValidatorSecondThread(WhiteListFlatFileOptions options, int processorCount)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = options.ValidatorSecondThread;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        return options.Profile != WhiteListFlatFileProfile.Memory && processorCount >= MinProcessorsForValidatorSecondThread;
    }

    /// <summary>
    /// How the disk store reads a day file: <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/> when the app set it, else
    /// <see cref="WhiteListFlatFileReadMethod.RandomAccess"/> with <see cref="WhiteListFlatFileProfile.Memory"/> and
    /// <see cref="WhiteListFlatFileReadMethod.MemoryMapped"/> with the other profiles. Whoever builds the store from the flat-file
    /// options passes the result as the store's read method: the store itself takes no <see cref="WhiteListFlatFileOptions"/>.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="diskOptions">The store's validated options.</param>
    internal static WhiteListFlatFileReadMethod ReadMethod(WhiteListFlatFileOptions options, WhiteListFlatFileDiskStoreOptions diskOptions)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = diskOptions.ReadMethod;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        return options.Profile == WhiteListFlatFileProfile.Memory ? WhiteListFlatFileReadMethod.RandomAccess : WhiteListFlatFileReadMethod.MemoryMapped;
    }

    /// <summary>The fewest logical processors a profile-chosen pipelined decode needs: the producer, the decoder and the system's own work.</summary>
    internal const int PipelinedProcessorCount = 3;

    /// <summary>
    /// How a refresh decodes the archive: <see cref="WhiteListFlatFileOptions.DecodeMethod"/> when the app set it, else
    /// <see cref="WhiteListFlatFileDecodeMethod.Pipelined"/> with <see cref="WhiteListFlatFileProfile.Speed"/> on a machine with at least
    /// <see cref="PipelinedProcessorCount"/> logical processors, and <see cref="WhiteListFlatFileDecodeMethod.SingleStream"/> otherwise
    /// (the other profiles, or a Speed machine with fewer cores, where a second thread has no core of its own to run on). An explicit
    /// option wins on any machine.
    /// </summary>
    /// <param name="options">Validated options.</param>
    /// <param name="processorCount">The logical processors of the process (<see cref="Environment.ProcessorCount"/>).</param>
    internal static WhiteListFlatFileDecodeMethod DecodeMethod(WhiteListFlatFileOptions options, int processorCount)
    {
        // HasValue and GetValueOrDefault, not `??`: Stryker's mutant that drops the right side wouldn't compile (ADR-0028).
        var configured = options.DecodeMethod;
        if (configured.HasValue)
            return configured.GetValueOrDefault();

        var pipelined = options.Profile == WhiteListFlatFileProfile.Speed && processorCount >= PipelinedProcessorCount;
        return pipelined ? WhiteListFlatFileDecodeMethod.Pipelined : WhiteListFlatFileDecodeMethod.SingleStream;
    }
}
