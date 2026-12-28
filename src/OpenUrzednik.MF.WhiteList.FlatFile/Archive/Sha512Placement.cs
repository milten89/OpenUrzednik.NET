namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>Where the pipelined decode hashes the JSON with SHA-512 (#487).</summary>
internal enum Sha512Placement
{
    /// <summary>On the flow that decodes the JSON, as it reads each block.</summary>
    Inline = 0,

    /// <summary>On a thread of its own, which reads every block as a second consumer of the pipeline.</summary>
    Thread = 1,
}
