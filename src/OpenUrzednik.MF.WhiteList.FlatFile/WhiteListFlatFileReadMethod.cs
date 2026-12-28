namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// How <see cref="WhiteListFlatFileDiskStore"/> reads a stored day file for lookups (ADR-0027,
/// <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/>). The store's file, import and delete rules are the same for each, and
/// so is every answer; minor versions may add values.
/// </summary>
public enum WhiteListFlatFileReadMethod
{
    /// <summary>
    /// The day file is mapped into memory (the default of the <see cref="WhiteListFlatFileProfile.Balanced"/> and
    /// <see cref="WhiteListFlatFileProfile.Speed"/> profiles): a lookup reads one slot of a prefix index and one bucket of each list
    /// through the mapping, and the operating system's page cache keeps the pages in use and shares them between processes. A lookup
    /// takes about 0.25 µs to 4 µs; the mapped pages count against a Linux container's memory limit.
    /// </summary>
    MemoryMapped = 0,

    /// <summary>
    /// The day file is read with file reads (the default of the <see cref="WhiteListFlatFileProfile.Memory"/> profile): the two prefix
    /// indexes (512 KiB) are read into memory once, and a lookup reads the one bucket of each list it searches (about 3 KB in today's
    /// active list) with one positioned read. Nothing is mapped, so the process holds far less memory (about 73 MB of working set
    /// against about 300 MB on .NET 10, Windows), and a container's memory limit can't stall it; a lookup takes some tens of
    /// microseconds instead of about 1 to 4, a check about as long. The .NET build calls <c>RandomAccess.Read</c>; the netstandard2.0
    /// build (.NET Framework, .NET 8) takes a lock around each seek and read of a <see cref="FileStream"/>.
    /// </summary>
    RandomAccess = 1,
}
