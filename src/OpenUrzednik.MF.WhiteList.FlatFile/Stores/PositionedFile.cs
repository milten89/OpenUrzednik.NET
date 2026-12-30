#if NET
using Microsoft.Win32.SafeHandles;
#endif

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A file opened for positioned reads, which lookups on many threads share (ADR-0027): <c>RandomAccess.Read</c> of the file's handle on
/// .NET, which takes the offset with each call. netstandard2.0 has no such call, so a lock covers each seek and read of a
/// <see cref="FileStream"/> there.
/// </summary>
/// <remarks>
/// Like <see cref="MappedView"/>, the file is opened with <see cref="FileShare.Read"/> and <see cref="FileShare.Delete"/>: other
/// processes can read it, and the store can rename or delete it while it is open. Every range is checked against the length the file had
/// when it was opened, and a file that ends earlier makes the read throw <see cref="EndOfStreamException"/>.
/// </remarks>
internal sealed class PositionedFile : IDisposable
{
    private readonly FileStream _file;
#if NET
    private readonly SafeFileHandle _handle;
#else
    private readonly object _gate = new();
#endif

    // Takes over the stream, which it closes with itself.
    private PositionedFile(FileStream file, long length, DateTime lastWriteTimeUtc)
    {
        _file = file;
#if NET
        _handle = file.SafeFileHandle;
#endif
        Length = length;
        LastWriteTimeUtc = lastWriteTimeUtc;
    }

    /// <summary>The file's length in bytes when it was opened: every readable range ends at or before it.</summary>
    internal long Length { get; }

    /// <summary>
    /// The file's last write time (UTC) when it was opened, read from the open handle on .NET. netstandard2.0 has no handle overload, so
    /// it reads the path's time before opening: a file replaced in between then shows an older time than its own, never a newer one.
    /// </summary>
    internal DateTime LastWriteTimeUtc { get; }

    /// <summary>
    /// Opens the file at <paramref name="path"/>, if it holds at least <paramref name="minLength"/> bytes.
    /// </summary>
    /// <returns>The file, or <see langword="null"/> when it is shorter.</returns>
    /// <exception cref="FileNotFoundException">The file doesn't exist (any more).</exception>
    /// <exception cref="IOException">The file can't be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static PositionedFile? Open(string path, long minLength) => Open(path, minLength, OpenForReads);

    /// <summary>
    /// Opens the file at <paramref name="path"/> through <paramref name="open"/>, if it holds at least <paramref name="minLength"/> bytes.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="minLength">The fewest bytes the file must hold.</param>
    /// <param name="open">Opens the file for reads (<see cref="OpenForReads"/> in production; a test that shrinks the file while it is open
    /// shares writes, which Windows refuses otherwise, #503).</param>
    /// <returns>The file, or <see langword="null"/> when it is shorter.</returns>
    /// <exception cref="FileNotFoundException">The file doesn't exist (any more).</exception>
    /// <exception cref="IOException">The file can't be opened.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static PositionedFile? Open(string path, long minLength, Func<string, FileStream> open)
    {
#if !NET
        var lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
#endif
        // Unless the file takes the stream, the guard closes it and any exception goes on (ADR-0027: clean up and rethrow).
        using var guard = new DisposeGuard<FileStream>(open(path));
        var length = guard.Value.Length;
        if (length < minLength)
            return null;

#if NET
        var lastWriteTimeUtc = File.GetLastWriteTimeUtc(guard.Value.SafeFileHandle);
#endif
        var file = new PositionedFile(guard.Value, length, lastWriteTimeUtc);
        guard.Release();
        return file;
    }

    /// <summary>
    /// Opens the file for positioned reads, sharing reads and deletes only: other processes can read it, the store can rename or delete it,
    /// and on Windows no other handle can write to it while it is open (on Linux one can).
    /// </summary>
    internal static FileStream OpenForReads(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.RandomAccess);

    /// <summary>
    /// Reads the bytes [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="count"/>) of the file into
    /// <paramref name="buffer"/>, from its first byte.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The range doesn't lie inside the file's length when it was opened, or the buffer is
    /// shorter than <paramref name="count"/>.</exception>
    /// <exception cref="EndOfStreamException">The file ends before the range does (it was truncated).</exception>
    /// <exception cref="IOException">The file can't be read.</exception>
    internal void ReadExactly(long offset, byte[] buffer, int count) => ReadExactly(offset, buffer, 0, count);

    /// <summary>
    /// Reads the bytes [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="count"/>) of the file into
    /// <paramref name="buffer"/>, from <paramref name="start"/> on.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The range doesn't lie inside the file's length when it was opened, or the buffer
    /// holds fewer than <paramref name="count"/> bytes from <paramref name="start"/> on.</exception>
    /// <exception cref="EndOfStreamException">The file ends before the range does (it was truncated).</exception>
    /// <exception cref="IOException">The file can't be read.</exception>
    internal void ReadExactly(long offset, byte[] buffer, int start, int count)
    {
        // Every bound is checked before the read: a negative start or count or a buffer too short, then a negative offset or a range
        // past the end.
        if (start < 0 || count < 0 || start > buffer.Length - count)
            throw new ArgumentOutOfRangeException(nameof(start), "The range lies outside the buffer.");
        if (offset < 0 || offset > Length - count)
            throw new ArgumentOutOfRangeException(nameof(offset), "The range lies outside the file.");

        var done = 0;
        while (done < count)
        {
            var read = ReadAt(offset + done, buffer, start + done, count - done);
            if (read == 0)
                throw new EndOfStreamException("The day file ends before the range that was read.");
            done += read;
        }
    }

    /// <summary>Closes the file. A read must not run after it.</summary>
    public void Dispose() => _file.Dispose();

    // One read of at most `count` bytes at `offset`; 0 at the end of the file.
    private int ReadAt(long offset, byte[] buffer, int start, int count)
    {
#if NET
        return RandomAccess.Read(_handle, buffer.AsSpan(start, count), offset);
#else
        lock (_gate)
        {
            _file.Position = offset;
            return _file.Read(buffer, start, count);
        }
#endif
    }
}
