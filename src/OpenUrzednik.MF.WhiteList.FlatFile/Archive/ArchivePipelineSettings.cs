namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// The block size, depth and SHA-512 placement of one pipelined decode (<see cref="ArchiveDecoder"/>): the defaults in production,
/// small ones in tests.
/// </summary>
internal sealed class ArchivePipelineSettings
{
    /// <summary>The size of one block of the JSON the producer reads (1 MiB).</summary>
    internal const int DefaultBlockLength = 1024 * 1024;

    /// <summary>The most blocks in flight (8, so 8 MiB of buffers).</summary>
    internal const int DefaultDepth = 8;

    // Per build, because the benchmark of #487 measures the placement on each (net10.0 and netstandard2.0, which serves .NET 8 and
    // .NET Framework); the thread stays only where it wins by at least 2 %. Both start inline.
#if NET
    internal const Sha512Placement DefaultSha512Placement = Sha512Placement.Inline;
#else
    internal const Sha512Placement DefaultSha512Placement = Sha512Placement.Inline;
#endif

    /// <summary>The size of one block.</summary>
    internal int BlockLength { get; init; } = DefaultBlockLength;

    /// <summary>The most blocks in flight: the pool's size, so the producer stops when the consumers are this far behind.</summary>
    internal int Depth { get; init; } = DefaultDepth;

    /// <summary>Where the JSON's SHA-512 runs.</summary>
    internal Sha512Placement Sha512 { get; init; } = DefaultSha512Placement;

    /// <summary>Runs once the producer's and the hash thread's tasks have started (the second is null with the inline placement); tests check that both ended.</summary>
    internal Action<Task, Task?>? Started { get; init; }
}
