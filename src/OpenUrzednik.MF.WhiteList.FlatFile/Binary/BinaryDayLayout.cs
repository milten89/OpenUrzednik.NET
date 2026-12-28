namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Where each section of a binary day file starts, from the counts: the sections follow each other without gaps, except the zeros that
/// put the block table at a multiple of <see cref="BinaryDayFormat.BlockSize"/>.
/// </summary>
internal readonly struct BinaryDayLayout(long activeCount, long exemptCount, int maskCount)
{
    internal long ExemptListOffset => BinaryDayFormat.ActiveListOffset + (activeCount * WhiteListFlatFileHash.Size);

    internal long ActiveIndexOffset => ExemptListOffset + (exemptCount * WhiteListFlatFileHash.Size);

    internal long ExemptIndexOffset => ActiveIndexOffset + BinaryDayFormat.IndexLength;

    internal long MasksOffset => ExemptIndexOffset + BinaryDayFormat.IndexLength;

    /// <summary>The end of the masks, where the zeros before the block table start.</summary>
    internal long MasksEnd => MasksOffset + ((long)maskCount * BinaryDayFormat.MaskLength);

    /// <summary>The block table's start: the end of the masks rounded up to a multiple of <see cref="BinaryDayFormat.BlockSize"/>.</summary>
    internal long TableOffset => (MasksEnd + BinaryDayFormat.BlockSize - 1) / BinaryDayFormat.BlockSize * BinaryDayFormat.BlockSize;

    /// <summary>The blocks of [<see cref="BinaryDayFormat.ActiveListOffset"/>, <see cref="TableOffset"/>), one table entry each.</summary>
    internal long BlockCount => (TableOffset - BinaryDayFormat.ActiveListOffset) / BinaryDayFormat.BlockSize;

    /// <summary>The block table's length in bytes.</summary>
    internal long TableLength => BlockCount * BinaryDayFormat.BlockChecksumLength;

    internal long FileLength => TableOffset + TableLength;
}
