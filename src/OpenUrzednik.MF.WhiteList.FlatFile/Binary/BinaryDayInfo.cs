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

    internal BinaryDayLayout Layout => new(ActiveCount, ExemptCount, Masks.Count);
}
