using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/>: one stored day file, read with one of the store's read methods
/// (<see cref="WhiteListFlatFileReadMethod"/>; ADR-0027). The store's file rules (the opening, the lease, the identity of the file, the
/// damaged blocks) don't depend on the method, so <see cref="DayDirectory"/> works with this type.
/// </summary>
/// <param name="info">The day's info.</param>
/// <param name="blocks">The checks of the day file's blocks, which each read method makes before it answers from a block (#506).</param>
internal abstract class FileDayLookup(WhiteListFlatFileDayInfo info, BlockChecks blocks) : DayLookup(info)
{
    /// <summary>The file's length in bytes when it was opened.</summary>
    internal abstract long FileLength { get; }

    /// <summary>The file's last write time (UTC), read when it was opened.</summary>
    internal abstract DateTime LastWriteTimeUtc { get; }

    /// <summary>
    /// Called once per damaged block, with its offset, by the first lookup that finds it; the store logs it. Set before the lookup is
    /// shared.
    /// </summary>
    internal Action<long>? OnBlockDamaged
    {
        get => Blocks.Damaged;
        set => Blocks.Damaged = value;
    }

    /// <summary>The checks of the day file's blocks.</summary>
    protected BlockChecks Blocks { get; } = blocks;

    /// <summary>Whether a lookup checked block <paramref name="block"/> against the table and found it intact.</summary>
    internal bool IsVerified(long block) => Blocks.IsVerified(block);

    /// <summary>
    /// Opens the day file at <paramref name="path"/> with <paramref name="readMethod"/> and reads its info.
    /// </summary>
    /// <param name="readMethod">A defined value (the store's options are validated).</param>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or the error of a file that doesn't fit its header (<see cref="MappedDayLookup.Open(string, DateOnly)"/>, <see cref="RandomAccessDayLookup.Open(string, DateOnly)"/>).</returns>
    /// <exception cref="IOException">The file can't be opened or mapped (<see cref="FileNotFoundException"/> when it is gone).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<FileDayLookup> Open(WhiteListFlatFileReadMethod readMethod, string path, DateOnly day)
    {
        if (readMethod == WhiteListFlatFileReadMethod.RandomAccess)
            return Upcast(RandomAccessDayLookup.Open(path, day));

        return Upcast(MappedDayLookup.Open(path, day));
    }

    /// <summary>
    /// Reads and checks a day file's header: its fields, the day it holds against <paramref name="day"/>, and its length against its
    /// counts. Both read methods open a day with it.
    /// </summary>
    /// <param name="headerBytes">The file's first <see cref="BinaryDayFormat.HeaderLength"/> bytes.</param>
    /// <param name="day">The day the file's name says it holds.</param>
    /// <param name="fileLength">The file's length in bytes.</param>
    /// <param name="header">The header, when there is no error.</param>
    /// <returns>A <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/> or
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, or <see langword="null"/>.</returns>
    internal static OpenUrzednikError? CheckHeader(ReadOnlySpan<byte> headerBytes, DateOnly day, long fileLength, out BinaryDayHeader header)
    {
        var invalidField = BinaryDayHeader.TryRead(headerBytes, out header);
        if (invalidField is not null)
            return new WhiteListFlatFileHeaderInvalidError("The hot store's day file has an invalid header.", invalidField);
        if (header.Date.DayNumber != day.DayNumber)
        {
            return new WhiteListFlatFileDateMismatchError("The hot store's day file holds another day than its name.", day.ToPublicDate(),
                header.Date.ToPublicDate());
        }

        if (fileLength != header.Layout.FileLength)
        {
            return new WhiteListFlatFileCountMismatchError("The hot store's day file's length doesn't match the counts in its header.",
                header.ActiveCount, header.ExemptCount, header.MaskCount, header.Layout.FileLength, fileLength);
        }

        return null;
    }

    /// <summary>
    /// The header's checksum against the header and the block table: the table vouches for the blocks only when the header's checksum
    /// covers it.
    /// </summary>
    /// <returns>The mismatch, or <see langword="null"/>.</returns>
    internal static WhiteListFlatFileChecksumMismatchError? CheckTable(ReadOnlySpan<byte> headerBytes, ReadOnlySpan<byte> table)
        => BinaryDayValidator.CheckHeaderChecksum(headerBytes, table, "The hot store's day file's header and block table don't match their XXH128.");

    /// <summary>The error of a block of the masks (or of the zeros after them) that doesn't match its checksum, found by the opening.</summary>
    /// <param name="offset">The block's offset in the file.</param>
    internal static WhiteListFlatFileBlockDamagedError MasksBlockDamaged(long offset)
        => new("A block of the hot store's day file that holds its masks doesn't match its checksum.", offset);

    /// <summary>
    /// Checks the zeros between the masks and the block table, and reads the masks: the opening checks them after the blocks that hold
    /// them.
    /// </summary>
    /// <param name="masksAndPadding">The bytes from the masks' start to the table's start.</param>
    /// <param name="maskCount">The header's mask count.</param>
    /// <param name="masks">The masks as strings, when there is no error.</param>
    /// <returns>A <see cref="WhiteListFlatFileHeaderInvalidError"/> (<c>padding</c> or <c>masks</c>), or <see langword="null"/>.</returns>
    internal static OpenUrzednikError? ReadMasks(byte[] masksAndPadding, int maskCount, out string[] masks)
    {
        masks = new string[maskCount];
        if (!BlockTable.IsPadding(masksAndPadding.AsSpan(maskCount * BinaryDayFormat.MaskLength)))
            return new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds other bytes than zeros before its block table.", "padding");

        for (var i = 0; i < masks.Length; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(masksAndPadding.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds an invalid mask.", "masks");
            masks[i] = Encoding.ASCII.GetString(masksAndPadding, offset, BinaryDayFormat.MaskLength);
        }

        return null;
    }

    /// <summary>The day's info from its header and masks.</summary>
    internal static WhiteListFlatFileDayInfo InfoOf(BinaryDayHeader header, string[] masks)
        => new(header.Date.ToPublicDate(), header.TransformationCount, masks, header.ActiveCount, header.ExemptCount);

    private static OpenUrzednikResult<FileDayLookup> Upcast<T>(OpenUrzednikResult<T> opened)
        where T : FileDayLookup
        => opened.IsSuccess ? new(opened.Value) : OpenUrzednikResult.Failure<FileDayLookup>(opened.Errors);
}
