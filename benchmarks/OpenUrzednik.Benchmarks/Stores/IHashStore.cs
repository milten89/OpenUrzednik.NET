using OpenUrzednik.MF.WhiteList.FlatFile;

namespace OpenUrzednik.Benchmarks.Stores;

/// <summary>
/// A prototype hot store of one day (#362): the lookups the verifier will make (ADR-0027), the active list first, then the exempt
/// list. Every prototype implements it, and so can another library's lookup later: one more <see cref="StoreKind"/> and a case in
/// <see cref="HashStores.Open"/>.
/// </summary>
/// <remarks>Implementations aren't thread-safe: one per thread (the benchmarks and the reader processes use one each).</remarks>
internal interface IHashStore : IDisposable
{
    /// <summary>The list holding <paramref name="hash"/>, or <see cref="WhiteListFlatFileList.None"/>.</summary>
    WhiteListFlatFileList Find(in WhiteListFlatFileHash hash);

    /// <summary>
    /// The position in <paramref name="candidates"/> of the first one either list holds (the lowest candidate wins), or -1; one call
    /// for all mask candidates. <paramref name="list"/> is where it was found.
    /// </summary>
    int FindFirst(ReadOnlySpan<WhiteListFlatFileHash> candidates, out WhiteListFlatFileList list);

    /// <summary>The bytes the store keeps on disk (or in managed memory, for the in-memory store).</summary>
    long SizeInBytes { get; }
}

/// <summary>The prototype stores: the read methods of question 1 and the SQLite store of question 2 (#362).</summary>
public enum StoreKind
{
    /// <summary>The binary day file, a bucket of the 64K prefix index read with <c>RandomAccess</c> (a seek and a read on .NET Framework).</summary>
    RandomAccess,

    /// <summary>The binary day file memory-mapped, read through a pointer span.</summary>
    MemoryMapped,

    /// <summary>Both lists in a managed <see cref="WhiteListFlatFileHash"/> array with a prefix index: the upper bound.</summary>
    ManagedArray,

    /// <summary>A SQLite database, one <c>WITHOUT ROWID</c> table with a <c>BLOB</c> primary key per list.</summary>
    Sqlite,

    /// <summary>The library's <c>WhiteListFlatFileDiskStore</c> (#322), through its public <c>FindAsync</c>.</summary>
    LibraryDisk,

    /// <summary>The library's <c>WhiteListFlatFileMemoryStore</c> (#322), through its public <c>FindAsync</c>.</summary>
    LibraryMemory,

    /// <summary>The library's <c>WhiteListFlatFileDiskStore</c> with <c>ReadMethod = RandomAccess</c> (#480), through its public <c>FindAsync</c>.</summary>
    LibraryDiskRandomAccess,
}
