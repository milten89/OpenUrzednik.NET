namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// What a verified binary day file holds besides its lists: the day, the number of rounds, the counts and the masks.
/// </summary>
internal sealed class BinaryDayInfo(DateOnly date, int transformationCount, long activeCount, long exemptCount, IReadOnlyList<string> masks)
{
    internal DateOnly Date { get; } = date;

    internal int TransformationCount { get; } = transformationCount;

    internal long ActiveCount { get; } = activeCount;

    internal long ExemptCount { get; } = exemptCount;

    internal IReadOnlyList<string> Masks { get; } = masks;

    /// <summary>
    /// The blocks of the lists and the indexes that don't match the block table, in ascending order: set only by
    /// <see cref="BinaryDayValidator.ValidateDamagedAsync"/> (#553); empty for a file checked in full.
    /// </summary>
    internal long[] DamagedBlocks { get; init; } = Array.Empty<long>();

    internal BinaryDayLayout Layout => new(ActiveCount, ExemptCount, Masks.Count);
}
