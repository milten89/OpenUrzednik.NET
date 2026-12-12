using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Json;

/// <summary>
/// The buffer and limits of one <see cref="JsonDayDecoder"/> run: the defaults in production, smaller ones in tests.
/// </summary>
internal sealed class DecoderSettings
{
    /// <summary>The read buffer, and so the longest JSON token the decoder accepts.</summary>
    internal int BufferLength { get; init; } = JsonDayDecoder.DefaultBufferLength;

    /// <summary>The most bytes of JSON accepted.</summary>
    internal long MaxLength { get; init; } = FlatFileLimits.MaxJsonLength;

    /// <summary>The most hashes accepted in each list.</summary>
    internal long MaxListCount { get; init; } = FlatFileLimits.MaxListCount;

    /// <summary>Wraps each file stream the binary writer opens (the identity in production; tests make the I/O asynchronous).</summary>
    internal Func<Stream, Stream> WrapFile { get; init; } = static stream => stream;
}
