namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// How <see cref="WhiteListFlatFileDiskStore"/> reads a stored day file for lookups (ADR-0027,
/// <see cref="WhiteListFlatFileDiskStoreOptions.ReadMethod"/>). Minor versions add values, as the performance profiles bring other read
/// methods; the store's file, import and delete rules are the same for each.
/// </summary>
public enum WhiteListFlatFileReadMethod
{
    /// <summary>
    /// The day file is mapped into memory (the default today): a lookup reads one slot of a prefix index and one bucket of each list
    /// through the mapping, and the operating system's page cache keeps the pages in use and shares them between processes.
    /// </summary>
    MemoryMapped = 0,
}
