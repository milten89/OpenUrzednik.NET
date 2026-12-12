namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Where each section of a binary day file starts, from the counts: the sections follow each other without gaps.
/// </summary>
internal readonly struct BinaryDayLayout(long activeCount, long exemptCount, int maskCount)
{
    internal long ExemptListOffset => BinaryDayFormat.ActiveListOffset + (activeCount * WhiteListFlatFileHash.Size);

    internal long ActiveIndexOffset => ExemptListOffset + (exemptCount * WhiteListFlatFileHash.Size);

    internal long ExemptIndexOffset => ActiveIndexOffset + BinaryDayFormat.IndexLength;

    internal long MasksOffset => ExemptIndexOffset + BinaryDayFormat.IndexLength;

    internal long FileLength => MasksOffset + ((long)maskCount * BinaryDayFormat.MaskLength);
}
