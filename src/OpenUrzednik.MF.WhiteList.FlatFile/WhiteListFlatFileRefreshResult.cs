namespace OpenUrzednik.MF.WhiteList.FlatFile;

/// <summary>
/// What a refresh or a restore of <see cref="WhiteListFlatFileRefresher"/> did (ADR-0027): the day it brought into the hot store, where
/// it took the day from, the days the retention policy deleted from the hot store, and whether a damaged archive was replaced.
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
    /// <param name="replacedDamagedArchive">Whether the day's stored archive failed its check and a checked download replaced it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="day"/> or <paramref name="deletedDays"/> is <see langword="null"/>.</exception>
    public WhiteListFlatFileRefreshResult(WhiteListFlatFileDayInfo day, WhiteListFlatFileRefreshSource source, IReadOnlyList<DateTime> deletedDays,
        bool replacedDamagedArchive)
    {
        ArgumentNullException.ThrowIfNull(day);
        ArgumentNullException.ThrowIfNull(deletedDays);

        Day = day;
        Source = source;
        DeletedDays = deletedDays;
        ReplacedDamagedArchive = replacedDamagedArchive;
    }

    /// <summary>Gets the info of the day in the hot store.</summary>
    public WhiteListFlatFileDayInfo Day { get; }

    /// <summary>Gets where the day came from: the hot store (nothing to import), its archive, a download or its previous archive.</summary>
    public WhiteListFlatFileRefreshSource Source { get; }

    /// <summary>
    /// Gets the days the retention policy deleted from the hot store after the import (midnight, <see cref="DateTimeKind.Unspecified"/>),
    /// in the order the policy selected them; a day another process deleted meanwhile counts too. Empty when it deleted none.
    /// </summary>
    public IReadOnlyList<DateTime> DeletedDays { get; }

    /// <summary>
    /// Gets a value indicating whether the day's stored archive failed its check and a checked download replaced it; the archive store
    /// keeps the damaged one as the day's previous archive (<see cref="WhiteListFlatFileOptions.DamagedArchive"/>). Then
    /// <see cref="Source"/> is <see cref="WhiteListFlatFileRefreshSource.Download"/>.
    /// </summary>
    public bool ReplacedDamagedArchive { get; }

    /// <summary>Indicates whether both results have the same values and the same deleted days in the same order.</summary>
    /// <param name="other">The result to compare with.</param>
    /// <returns><see langword="true"/> when every value and every deleted day is equal.</returns>
    public bool Equals(WhiteListFlatFileRefreshResult? other)
        => other is not null
           && Day.Equals(other.Day)
           && Source == other.Source
           && ReplacedDamagedArchive == other.ReplacedDamagedArchive
           && DeletedDays.SequenceEqual(other.DeletedDays);

    /// <inheritdoc />
    public override int GetHashCode() => (Day, Source, ReplacedDamagedArchive, DeletedDays.Count).GetHashCode();
}
