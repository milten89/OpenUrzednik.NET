namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// How a refresh decodes the ministry's <c>.7z</c> archive into the binary day file (ADR-0027,
/// <see cref="WhiteListFlatFileOptions.DecodeMethod"/>). The day file is the same for each, and so are the errors of a well-formed or header-damaged archive (an archive damaged inside its
/// compressed data may report the JSON's own error with <see cref="Pipelined"/>, where <see cref="SingleStream"/> reports the archive's;
/// both are a <c>SerializationError</c>); minor versions may add values.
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
    /// than <see cref="SingleStream"/>), while the calling flow decodes the JSON and writes the day file. A refresh then takes about
    /// as long as the slower of the two steps instead of their sum (the prototype of #487, which also wrote the day file on a thread of its own and hashed
    /// the JSON on another, took 11.20 s against 12.19 s with one stream on the real day of 14.12.2026, .NET 10, Windows). The bytes
    /// are decoded in the same order, so the day file and the errors are the same (but for damaged compressed data, above); the calling
    /// flow blocks while it waits for a block.
    /// </summary>
    Pipelined = 1,
}
