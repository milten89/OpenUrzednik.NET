namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// How a refresh decodes the ministry's <c>.7z</c> archive into the binary day file (ADR-0027,
/// <see cref="WhiteListFlatFileOptions.DecodeMethod"/>). The day file is the same for each, and so are the errors of a well-formed or
/// header-damaged archive. For an archive damaged inside its compressed data either method may report the JSON's own error where the
/// other reports the archive's (both are a <c>SerializationError</c>): their reads differ, the pipeline's 1 MiB blocks against the
/// decoder's 256 KiB. Minor versions may add values.
/// </summary>
public enum WhiteListFlatFileDecodeMethod
{
    /// <summary>
    /// One stream (the default of the <see cref="WhiteListFlatFileProfile.Memory"/> and <see cref="WhiteListFlatFileProfile.Balanced"/>
    /// profiles): the calling flow decompresses the archive, decodes the JSON, hashes it and writes the day file one block after the
    /// other, so a refresh holds no buffers beyond the decoder's own and starts no thread.
    /// </summary>
    SingleStream = 0,

    /// <summary>
    /// A bounded pipeline (what <see cref="WhiteListFlatFileProfile.Speed"/> uses on a machine with at least three logical
    /// processors): a thread of its own decompresses the archive into 1 MiB blocks, at most 8 of them in flight (8 MiB more memory
    /// than <see cref="SingleStream"/>), while the calling flow decodes the JSON, hashes it and writes the day file. A refresh then
    /// takes about as long as the slower of the two steps instead of their sum, and the decompression is most of it: on the real day
    /// of 14.12.2026 (Windows, 24 logical processors) a refresh took 11.96 s against 12.25 s with one stream on .NET 10 (2.4 % less)
    /// and 15.95 s against 16.66 s on .NET Framework (4.3 % less), for about 8.4 MB more peak working set (#487's benchmark run,
    /// docs/benchmarks/2026-12-28-pipelined-refresh). The bytes are decoded in the same order, so the day file and the errors are the
    /// same (but for damaged compressed data, above); the calling flow blocks while it waits for a block.
    /// </summary>
    Pipelined = 1,
}
