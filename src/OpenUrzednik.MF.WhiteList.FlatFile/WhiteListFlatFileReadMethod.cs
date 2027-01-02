namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// How <see cref="WhiteListFlatFileDiskStore"/> reads a stored day file for lookups (ADR-0027,
/// <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/>). The store's file, import, replace and delete rules are the same for
/// each, and so is every answer; minor versions may add values.
/// </summary>
public enum WhiteListFlatFileReadMethod
{
    /// <summary>
    /// The day file is mapped into memory (the default of the <see cref="WhiteListFlatFileProfile.Balanced"/> and
    /// <see cref="WhiteListFlatFileProfile.Speed"/> profiles): a lookup reads one slot of a prefix index and one bucket of each list
    /// through the mapping, and the operating system's page cache keeps the pages in use and shares them between processes. A lookup
    /// takes about 0.3 to 0.4 µs for a hit or a miss (.NET 10, Windows); the mapped pages count against a Linux container's memory limit.
    /// </summary>
    MemoryMapped = 0,

    /// <summary>
    /// The day file is read with file reads (the default of the <see cref="WhiteListFlatFileProfile.Memory"/> profile when the dependency
    /// injection package builds the store): the two prefix indexes (512 KiB) are read into memory once, and a lookup reads the one bucket
    /// of each list it searches (about 3 KB in today's active list) with one positioned read. Nothing is mapped, so the process holds
    /// far less memory (a prototype of this design measured about 73 MB of working set against about 300 MB mapped, .NET 10, Windows;
    /// #464), and a container's memory limit can't stall it. A lookup takes about 4 to 7 µs (.NET 10, Windows) instead of about
    /// 0.3 to 0.4 µs, and a whole check about as long. The .NET build calls <c>RandomAccess.Read</c>; the netstandard2.0 build
    /// (.NET Framework, .NET 8) takes a lock around each seek and read of a <see cref="FileStream"/>.
    /// </summary>
    RandomAccess = 1,
}
