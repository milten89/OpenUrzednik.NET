namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// One archive an <see cref="IWhiteListFlatFileArchiveStore"/> keeps (ADR-0027): its day and its length, which the refresher and a
/// store's size limit count.
/// </summary>
/// <param name="Date">The day of the archive (midnight, <see cref="DateTimeKind.Unspecified"/> in the built-in store).</param>
/// <param name="Length">The archive's length in bytes.</param>
public sealed record WhiteListFlatFileArchiveInfo(DateTime Date, long Length);
