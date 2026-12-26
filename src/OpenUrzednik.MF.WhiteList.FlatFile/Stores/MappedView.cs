using System.IO.MemoryMappedFiles;

using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A whole file mapped read-only into memory, read through spans (ADR-0027). This is the package's only pointer code (unsafe code
/// approved by the maintainer on 23.12.2026): <see cref="Read"/> checks every range against the file's length before it makes a span,
/// so no span reaches past the file, whatever the file's header says.
/// </summary>
/// <remarks>
/// The view holds its own <see cref="FileStream"/>, opened with <see cref="FileShare.Read"/> and <see cref="FileShare.Delete"/>: other
/// processes can read and map the file too, and the store can rename or delete it while it is mapped. Disposing unmaps the file; a
/// span read before must not be used after that, so the store disposes a view only when no lookup holds it (<see cref="DayLease"/>).
/// </remarks>
internal sealed unsafe class MappedView : IDisposable
{
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _accessor;
    private readonly byte* _start;
    private int _disposed;

    // Maps the whole of `file`, which the map owns from here (leaveOpen: false) and closes with itself. The view starts at offset 0,
    // which is aligned to the allocation granularity, so the pointer is the file's first byte (PointerOffset is 0).
    private MappedView(FileStream file, long length, DateTime lastWriteTimeUtc)
    {
        Length = length;
        LastWriteTimeUtc = lastWriteTimeUtc;
        _map = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);
        _accessor = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        byte* pointer = null;
        _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
        _start = pointer;
    }

    /// <summary>The file's length in bytes when it was mapped: every readable range ends at or before it.</summary>
    internal long Length { get; }

    /// <summary>
    /// The file's last write time (UTC) when it was mapped, read from the open handle on .NET. netstandard2.0 has no handle overload, so
    /// it reads the path's time before opening: a file replaced in between then shows an older time than its own, never a newer one.
    /// </summary>
    internal DateTime LastWriteTimeUtc { get; }

    /// <summary>
    /// Maps the file at <paramref name="path"/>, if it holds at least <paramref name="minLength"/> bytes (at least 1).
    /// </summary>
    /// <returns>The view, or <see langword="null"/> when the file is shorter.</returns>
    /// <exception cref="FileNotFoundException">The file doesn't exist (any more).</exception>
    /// <exception cref="IOException">The file can't be opened or mapped.</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static MappedView? Open(string path, long minLength)
    {
#if !NET
        var lastWriteTimeUtc = File.GetLastWriteTimeUtc(path);
#endif
        // Unless the view takes the file, the guard closes it and any exception goes on (ADR-0027: clean up and rethrow). A failure
        // after the map exists (the process out of address space) leaves the map's handle to its finalizer.
        using var guard = new DisposeGuard<FileStream>(
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1, FileOptions.RandomAccess));
        var file = guard.Value;
        var length = file.Length;
        if (length < minLength)
            return null;

#if NET
        var lastWriteTimeUtc = File.GetLastWriteTimeUtc(file.SafeFileHandle);
#endif
        var view = new MappedView(file, length, lastWriteTimeUtc);

        // Stryker disable once Statement : equivalent on Linux, where CI mutates: Unix's MemoryMappedFile keeps its own reference to the file handle, so closing the stream here changes nothing until the map is disposed; on Windows MappedViewTest.Open_File_HoldsItUntilDisposed kills it
        guard.Release();
        return view;
    }

    /// <summary>
    /// The bytes [<paramref name="offset"/>, <paramref name="offset"/> + <paramref name="length"/>) of the file.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The range doesn't lie inside the file.</exception>
    internal ReadOnlySpan<byte> Read(long offset, int length)
    {
        // Every bound is checked before the pointer is used: a negative offset or length, or a range past the end.
        if (offset < 0 || length < 0 || offset > Length - length)
            throw new ArgumentOutOfRangeException(nameof(offset), "The range lies outside the mapped file.");

        return new ReadOnlySpan<byte>(_start + offset, length);
    }

    /// <summary>
    /// A read-only stream over the whole mapped file, from its first byte, e.g. to check the file through the mapping without reading it
    /// a second time. It reads through the view's <see cref="System.Runtime.InteropServices.SafeBuffer"/>, which keeps every read inside
    /// the view; dispose the stream before the view.
    /// </summary>
    internal Stream OpenRead() => new UnmanagedMemoryStream(_accessor.SafeMemoryMappedViewHandle, 0, Length);

    /// <summary>Whether <see cref="Dispose"/> unmapped the file.</summary>
    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Unmaps the file and closes it. Calling it again does nothing.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _accessor.SafeMemoryMappedViewHandle.ReleasePointer();
        _accessor.Dispose();
        _map.Dispose();
    }
}
