namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What a refresh, a restore or a repair of <see cref="WhiteListFlatFileRefresher"/> did (ADR-0027): the day it brought into the hot
/// store, where it took the day from, the days the retention policy deleted from the hot store, whether a damaged archive was replaced,
/// and how many damaged blocks a day imported from a damaged archive has.
/// </summary>
/// <remarks>Two results are equal when their values and their deleted days, in order, are equal.</remarks>
public sealed record WhiteListFlatFileRefreshResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WhiteListFlatFileRefreshResult"/> class.
    /// </summary>
    /// <param name="day">The info of the day in the hot store.</param>
    /// <param name="source">Where the day came from.</param>
    /// <param name="deletedDays">The days the retention policy deleted from the hot store; empty when it deleted none.</param>
    /// <param name="replacedDamagedArchive">Whether the day's stored archive failed its check and a checked download, or the encoding of the
    /// ministry archive store's original, replaced it.</param>
    /// <param name="damagedBlockCount">The number of damaged blocks the day was imported with; 0 for a day checked in full.</param>
    /// <exception cref="ArgumentNullException"><paramref name="day"/> or <paramref name="deletedDays"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileRefreshResult(WhiteListFlatFileDayInfo day, WhiteListFlatFileRefreshSource source, IReadOnlyList<DateTime> deletedDays,
        bool replacedDamagedArchive, long damagedBlockCount)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(deletedDays);

        Day = day;
        Source = source;
        DeletedDays = deletedDays;
        ReplacedDamagedArchive = replacedDamagedArchive;
        DamagedBlockCount = damagedBlockCount;
    }

    /// <summary>Gets the info of the day in the hot store.</summary>
    public WhiteListFlatFileDayInfo Day { get; }

    /// <summary>
    /// Gets where the day came from: the hot store (nothing to import), its archive, a download, its previous archive or its original in
    /// the ministry archive store.
    /// </summary>
    public WhiteListFlatFileRefreshSource Source { get; }

    /// <summary>
    /// Gets the days the retention policy deleted from the hot store after the import (midnight, <see cref="DateTimeKind.Unspecified"/>),
    /// in the order the policy selected them; a day another process deleted meanwhile counts too. Empty when it deleted none.
    /// </summary>
    public IReadOnlyList<DateTime> DeletedDays { get; }

    /// <summary>
    /// Gets a value indicating whether the day's stored archive failed its check and a checked download, or the encoding of the day's
    /// original in the ministry archive store (#628), replaced it; the archive store keeps the damaged one as the day's previous archive
    /// (<see cref="WhiteListFlatFileOptions.DamagedArchive"/>). Then <see cref="Source"/> is
    /// <see cref="WhiteListFlatFileRefreshSource.Download"/> or <see cref="WhiteListFlatFileRefreshSource.MinistryArchive"/>.
    /// </summary>
    public bool ReplacedDamagedArchive { get; }

    /// <summary>
    /// Gets the number of 4 KiB blocks of the day's lists and prefix indexes that don't match their checksums, when the day was
    /// imported from a damaged archive as a last resort (#553): a day more than 30 days back, which the ministry no longer keeps, whose
    /// archive failed its check and <see cref="WhiteListFlatFileOptions.DamagedArchive"/>'s handling didn't replace it (there was no
    /// previous archive, or it couldn't be opened or failed its check too, and no original in the ministry archive store restored the
    /// day), the archive (else the previous one) only on such blocks, imported into a
    /// <see cref="WhiteListFlatFileMemoryStore"/> or a <see cref="WhiteListFlatFileDiskStore"/>. The lookups that would read a damaged
    /// block then return <see cref="WhiteListFlatFileBlockDamagedError"/>, and the others answer. <see cref="Source"/> is then
    /// <see cref="WhiteListFlatFileRefreshSource.Archive"/> or <see cref="WhiteListFlatFileRefreshSource.PreviousArchive"/>. 0 for a day
    /// checked in full.
    /// </summary>
    public long DamagedBlockCount { get; }

    /// <summary>Indicates whether both results have the same values and the same deleted days in the same order.</summary>
    /// <param name="other">The result to compare with.</param>
    /// <returns><see langword="true"/> when every value and every deleted day is equal.</returns>
    public bool Equals(WhiteListFlatFileRefreshResult? other)
        => other is not null
           && Day.Equals(other.Day)
           && Source == other.Source
           && ReplacedDamagedArchive == other.ReplacedDamagedArchive
           && DamagedBlockCount == other.DamagedBlockCount
           && DeletedDays.SequenceEqual(other.DeletedDays);

    /// <inheritdoc />
    public override int GetHashCode() => (Day, Source, ReplacedDamagedArchive, DamagedBlockCount, DeletedDays.Count).GetHashCode();
}
