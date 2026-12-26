namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests;

/// <summary>
/// A file stream (unbuffered) that records each <see cref="FileStream.Flush(bool)"/>: whether it went to the disk, and the stream's
/// position and length at that moment. A wrapper <see cref="Stream"/> can't see that call, since only <see cref="FileStream"/> has it.
/// </summary>
internal sealed class FlushRecordingFileStream(string path, FileMode mode, FileAccess access = FileAccess.Write, FileOptions options = FileOptions.None)
    : FileStream(path, mode, access, FileShare.None, 1, options)
{
    public List<(bool ToDisk, long Position, long Length)> Flushes { get; } = [];

    public override void Flush(bool flushToDisk)
    {
        Flushes.Add((flushToDisk, Position, Length));
        base.Flush(flushToDisk);
    }
}
