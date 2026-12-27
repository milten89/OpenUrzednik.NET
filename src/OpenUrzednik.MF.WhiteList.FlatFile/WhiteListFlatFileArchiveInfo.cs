namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// One day an <see cref="IWhiteListFlatFileArchiveStore"/> keeps (ADR-0027): its date and the length of its archives, which the
/// refresher and a store's size limit count.
/// </summary>
/// <param name="Date">The day of the archive (midnight, <see cref="DateTimeKind.Unspecified"/> in the built-in store).</param>
/// <param name="Length">The length in bytes of the day's archive and its previous archive together.</param>
public sealed record WhiteListFlatFileArchiveInfo(DateTime Date, long Length);
