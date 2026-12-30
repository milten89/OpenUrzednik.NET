using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Stalls;

/// <summary>
/// The download client's new work file (#548), made as the client makes it (<c>CreateNew</c>, read and write, its 1 MiB buffer,
/// asynchronous I/O), that reports its flush to the disk and its close to a <see cref="WriteTimeline"/>. It can also skip the flush to
/// the disk (the operating system's lazy writer writes the file later) and open the file with <see cref="FileOptions.WriteThrough"/>.
/// </summary>
internal sealed class TimedWorkFile : FileStream
{
    private readonly WriteTimeline _timeline;
    private readonly bool _flushToDisk;

    /// <param name="path">The new file.</param>
    /// <param name="options">The client's options for it; asynchronous I/O is added, as the client adds it.</param>
    /// <param name="timeline">Where the flush and the close are reported.</param>
    /// <param name="flushToDisk">False: a flush to the disk empties only the stream's own buffer, as <c>Flush(false)</c> does.</param>
    internal TimedWorkFile(string path, FileOptions options, WriteTimeline timeline, bool flushToDisk)
        : base(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, WhiteListFlatFileDownloadClient.WorkFileBufferSize, FileOptions.Asynchronous | options)
    {
        _timeline = timeline;
        _flushToDisk = flushToDisk;
    }

    public override void Flush(bool flushToDisk)
    {
        if (!flushToDisk)
        {
            base.Flush(flushToDisk: false);
            return;
        }

        _timeline.FlushStarted();
        base.Flush(_flushToDisk);
        _timeline.FlushEnded();
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            base.Dispose(disposing);
            return;
        }

        _timeline.CloseStarted();
        base.Dispose(disposing);
        _timeline.CloseEnded();
    }
}
