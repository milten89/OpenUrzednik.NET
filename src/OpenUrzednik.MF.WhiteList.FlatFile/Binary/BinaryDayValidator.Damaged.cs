using OpenUrzednik.Core;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

// The check of a file with damaged blocks, for the refresher's last resort (#553). A file of its own so that its mutants get a mutation
// shard of their own (ADR-0028's split by file, as DayDirectory.Opening.cs); the class's description is in BinaryDayValidator.cs.
internal static partial class BinaryDayValidator
{
    /// <summary>
    /// Checks a file whose lists and prefix indexes may hold damaged blocks, for a day the ministry no longer keeps (#553): the header,
    /// the day and the length as <see cref="ValidateAsync"/> does, then the block table, which it reads first, against the header's
    /// checksum, then every block against the table. A damaged block of a list or an index is recorded in
    /// <see cref="BinaryDayInfo.DamagedBlocks"/>; a damaged block that holds a mask or the zeros after the masks fails the day, as
    /// invalid masks or padding do. The order of the lists and the prefix indexes are checked only when no block is damaged, which
    /// leaves the day checked as <see cref="ValidateAsync"/> checks it: a damaged block would fail both, and the disk store's opening
    /// doesn't check them either.
    /// </summary>
    /// <param name="file">The whole file, readable and seekable, positioned at its start.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="secondThread">Whether the structural checks run on a second thread, as for <see cref="ValidateAsync"/>.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The day's info with its damaged blocks, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>,
    /// <see cref="WhiteListFlatFileDateMismatchError"/>, <see cref="WhiteListFlatFileCountMismatchError"/>,
    /// <see cref="WhiteListFlatFileChecksumMismatchError"/> (the header and the table) or <see cref="WhiteListFlatFileBlockDamagedError"/>
    /// (the first damaged block of the masks and the zeros after them), or with no damaged block a
    /// <see cref="WhiteListFlatFileNotSortedError"/>.</returns>
    /// <exception cref="IOException">The file can't be read.</exception>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateDamagedAsync(Stream file, DateOnly expectedDate, bool secondThread,
        CancellationToken cancellationToken)
    {
        var header = new byte[BinaryDayFormat.HeaderLength];
        var headerRead = await ReadHeaderAsync(file, header, expectedDate, cancellationToken).ConfigureAwait(false);
        if (headerRead.IsFailure)
            return OpenUrzednikResult.Failure<BinaryDayInfo>(headerRead.Errors);

        // The table first: only a table that the header's checksum covers can tell the damaged blocks from the others.
        var read = headerRead.Value;
        var layout = read.Layout;
        var table = new byte[layout.TableLength];
        file.Position = layout.TableOffset;
        await file.ReadExactlyAsync(table.AsMemory(), cancellationToken).ConfigureAwait(false);
        var checksumError = CheckHeaderChecksum(header, table, HeaderChecksumMessage);
        if (checksumError is not null)
            return Fail(checksumError);

        // The body as ValidateAsync reads it; the pass reads the table again at its end, and the one checked above is kept.
        file.Position = BinaryDayFormat.ActiveListOffset;
        var blocks = new BlockTableBuilder((int)layout.BlockCount);
        var checks = new StructuralChecks(read.MaskCount);
        var pass = new ReadPass(file, blocks, checks.Check, secondThread);
        await pass.RunAsync(running => ReadBodyAsync(file, read, running, cancellationToken)).ConfigureAwait(false);

        var damaged = new List<long>();
        var firstMasksBlock = BlockTable.Of(layout.MasksOffset);
        for (var block = 0; block < blocks.Count; block++)
        {
            if (blocks[block] == BlockTable.Entry(table, block))
                continue;
            if (block >= firstMasksBlock)
                return Fail(new WhiteListFlatFileBlockDamagedError("A block of the binary day file's masks doesn't match its checksum.", BlockTable.Offset(block)));
            damaged.Add(block);
        }

        if (!checks.PaddingValid)
            return Fail(PaddingInvalid());

        var listError = damaged.Count == 0 ? CheckLists(checks) : null;
        if (listError is not null)
            return Fail(listError);
        if (checks.Masks is null)
            return Fail(MasksInvalid());

        return new OpenUrzednikResult<BinaryDayInfo>(
            new BinaryDayInfo(read.Date, read.TransformationCount, read.ActiveCount, read.ExemptCount, checks.Masks) { DamagedBlocks = damaged.ToArray() });
    }
}
