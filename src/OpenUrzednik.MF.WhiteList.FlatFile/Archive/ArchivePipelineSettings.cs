namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// The block size and depth of one pipelined decode (<see cref="ArchiveDecoder"/>): the defaults in production, small ones in tests.
/// </summary>
internal sealed class ArchivePipelineSettings
{
    /// <summary>The size of one block of the JSON the producer reads (1 MiB).</summary>
    internal const int DefaultBlockLength = 1024 * 1024;

    /// <summary>The most blocks in flight (8, so 8 MiB of buffers).</summary>
    internal const int DefaultDepth = 8;

    /// <summary>The size of one block.</summary>
    internal int BlockLength { get; init; } = DefaultBlockLength;

    /// <summary>The most blocks in flight: the pool's size, so the producer stops when the consumer is this far behind.</summary>
    internal int Depth { get; init; } = DefaultDepth;

    /// <summary>Runs once the producer's task has started; tests check that it ended.</summary>
    internal Action<Task>? Started { get; init; }
}
