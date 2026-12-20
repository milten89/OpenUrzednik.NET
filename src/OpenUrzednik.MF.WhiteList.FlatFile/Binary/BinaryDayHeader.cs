using System.Buffers.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// The fields of a binary day file's header (<see cref="BinaryDayFormat"/>), written and checked here.
/// </summary>
internal readonly struct BinaryDayHeader(DateOnly date, int transformationCount, long activeCount, long exemptCount, int maskCount)
{
    internal DateOnly Date { get; } = date;

    internal int TransformationCount { get; } = transformationCount;

    internal long ActiveCount { get; } = activeCount;

    internal long ExemptCount { get; } = exemptCount;

    internal int MaskCount { get; } = maskCount;

    internal BinaryDayLayout Layout => new(ActiveCount, ExemptCount, MaskCount);

    /// <summary>Writes every field except the checksum into a zeroed header of <see cref="BinaryDayFormat.HeaderLength"/> bytes.</summary>
    internal void Write(Span<byte> header)
    {
        var layout = Layout;
        BinaryDayFormat.Magic.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(BinaryDayFormat.VersionOffset), BinaryDayFormat.Version);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(BinaryDayFormat.HeaderLengthOffset), BinaryDayFormat.HeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(BinaryDayFormat.DateOffset), DayDate.ToNumber(Date));
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(BinaryDayFormat.TransformationCountOffset), TransformationCount);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveCountOffset), ActiveCount);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptCountOffset), ExemptCount);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(BinaryDayFormat.MaskCountOffset), MaskCount);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(BinaryDayFormat.MaskLengthOffset), BinaryDayFormat.MaskLength);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveListOffsetOffset), BinaryDayFormat.ActiveListOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptListOffsetOffset), layout.ExemptListOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveIndexOffsetOffset), layout.ActiveIndexOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptIndexOffsetOffset), layout.ExemptIndexOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.MasksOffsetOffset), layout.MasksOffset);
        BinaryPrimitives.WriteInt64LittleEndian(header.Slice(BinaryDayFormat.FileLengthOffset), layout.FileLength);
    }

    /// <summary>
    /// Reads and checks a header of <see cref="BinaryDayFormat.HeaderLength"/> bytes (not its checksum).
    /// </summary>
    /// <returns><see langword="null"/> when the header is valid; else the name of the first invalid field (the values of
    /// <see cref="WhiteListFlatFileHeaderInvalidError.Field"/>).</returns>
    internal static string? TryRead(ReadOnlySpan<byte> header, out BinaryDayHeader result)
    {
        result = default;
        if (!header.Slice(0, BinaryDayFormat.Magic.Length).SequenceEqual(BinaryDayFormat.Magic))
            return "magic";
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(BinaryDayFormat.VersionOffset)) != BinaryDayFormat.Version)
            return "version";
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(BinaryDayFormat.HeaderLengthOffset)) != BinaryDayFormat.HeaderLength)
            return "headerLength";
        // Parsed before the condition, not inside it, so mutation testing can compile every mutant of it (ADR-0028, /stryker section 5).
        var dateValid = DayDate.TryFromNumber(BinaryPrimitives.ReadInt32LittleEndian(header.Slice(BinaryDayFormat.DateOffset)), out var date);
        if (!dateValid)
            return "date";

        var transformationCount = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(BinaryDayFormat.TransformationCountOffset));
        if (transformationCount < FlatFileLimits.MinTransformationCount || transformationCount > FlatFileLimits.MaxTransformationCount)
            return "transformationCount";

        var activeCount = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveCountOffset));
        if (activeCount < 0 || activeCount > FlatFileLimits.MaxListCount)
            return "activeCount";

        var exemptCount = BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptCountOffset));
        if (exemptCount < 0 || exemptCount > FlatFileLimits.MaxListCount)
            return "exemptCount";

        var maskCount = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(BinaryDayFormat.MaskCountOffset));
        if (maskCount < 0 || maskCount > FlatFileLimits.MaxMaskCount)
            return "maskCount";
        if (BinaryPrimitives.ReadInt32LittleEndian(header.Slice(BinaryDayFormat.MaskLengthOffset)) != BinaryDayFormat.MaskLength)
            return "maskLength";

        var read = new BinaryDayHeader(date, transformationCount, activeCount, exemptCount, maskCount);
        var layout = read.Layout;
        if (BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveListOffsetOffset)) != BinaryDayFormat.ActiveListOffset
            || BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptListOffsetOffset)) != layout.ExemptListOffset
            || BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ActiveIndexOffsetOffset)) != layout.ActiveIndexOffset
            || BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.ExemptIndexOffsetOffset)) != layout.ExemptIndexOffset
            || BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.MasksOffsetOffset)) != layout.MasksOffset)
            return "offsets";
        if (BinaryPrimitives.ReadInt64LittleEndian(header.Slice(BinaryDayFormat.FileLengthOffset)) != layout.FileLength)
            return "fileLength";
        // The unused bytes after the checksum stay zero, so a later version can give them a meaning.
        foreach (var reserved in header.Slice(BinaryDayFormat.ReservedOffset))
        {
            if (reserved != 0)
                return "reserved";
        }

        result = read;
        return null;
    }
}
