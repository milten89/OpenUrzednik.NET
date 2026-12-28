using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Checks a binary day file before the library uses it (ADR-0027): the header, the day, the length against the counts, the header's
/// checksum of the header and the block table, every block against the table (#506), the order of both lists, both indexes and the
/// masks. It reads the file once, front to back, and builds the table from the bytes it reads.
/// </summary>
internal static class BinaryDayValidator
{
    private const int BufferLength = BinaryDayFormat.IndexLength;

    /// <summary>
    /// Checks the file from its start.
    /// </summary>
    /// <param name="file">The whole file, readable and seekable (its <see cref="Stream.Length"/> is checked), positioned at its start.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The day's info, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/>,
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, <see cref="WhiteListFlatFileChecksumMismatchError"/> (the header and the table),
    /// <see cref="WhiteListFlatFileBlockDamagedError"/> (the first block that doesn't match the table) or
    /// <see cref="WhiteListFlatFileNotSortedError"/>.</returns>
    /// <exception cref="IOException">The file can't be read.</exception>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(Stream file, DateOnly expectedDate, CancellationToken cancellationToken)
    {
        var actualLength = file.Length;
        if (actualLength < BinaryDayFormat.HeaderLength)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The binary day file is shorter than its header.", "headerLength"));

        var header = new byte[BinaryDayFormat.HeaderLength];
        await file.ReadExactlyAsync(header.AsMemory(), cancellationToken).ConfigureAwait(false);
        var invalidField = BinaryDayHeader.TryRead(header, out var read);
        if (invalidField is not null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The binary day file's header is invalid.", invalidField));
        if (read.Date.DayNumber != expectedDate.DayNumber)
        {
            return Fail(new WhiteListFlatFileDateMismatchError("The binary day file holds another day than the one requested.",
                expectedDate.ToPublicDate(), read.Date.ToPublicDate()));
        }

        var expectedLength = read.Layout.FileLength;
        if (actualLength != expectedLength)
        {
            return Fail(new WhiteListFlatFileCountMismatchError("The binary day file's length doesn't match the counts in its header.",
                read.ActiveCount, read.ExemptCount, read.MaskCount, expectedLength, actualLength));
        }

        var layout = read.Layout;
        var blocks = new BlockTableBuilder((int)layout.BlockCount);
        var buffer = new byte[BufferLength];
        var active = new SortedHashScanner();
        var exempt = new SortedHashScanner();
        await ScanListAsync(file, read.ActiveCount, active, blocks, buffer, cancellationToken).ConfigureAwait(false);
        await ScanListAsync(file, read.ExemptCount, exempt, blocks, buffer, cancellationToken).ConfigureAwait(false);
        var expectedIndex = new byte[BinaryDayFormat.IndexLength];
        var activeIndexValid = await CheckIndexAsync(file, active, blocks, buffer, expectedIndex, cancellationToken).ConfigureAwait(false);
        var exemptIndexValid = await CheckIndexAsync(file, exempt, blocks, buffer, expectedIndex, cancellationToken).ConfigureAwait(false);

        var masksLength = read.MaskCount * BinaryDayFormat.MaskLength;
        await ReadAsync(file, blocks, buffer, masksLength, cancellationToken).ConfigureAwait(false);
        var masks = ReadMasks(buffer, read.MaskCount);

        var (paddingValid, table) = await ReadPaddingAndTableAsync(file, layout, blocks, buffer, cancellationToken).ConfigureAwait(false);

        var checksumError = CheckChecksums(header, table, blocks);
        if (checksumError is not null)
            return Fail(checksumError);
        if (!paddingValid)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The binary day file holds other bytes than zeros before its block table.", "padding"));

        var listError = CheckLists(active, exempt, activeIndexValid, exemptIndexValid);
        if (listError is not null)
            return Fail(listError);
        if (masks is null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The binary day file holds an invalid mask.", "masks"));

        return new OpenUrzednikResult<BinaryDayInfo>(
            new BinaryDayInfo(read.Date, read.TransformationCount, read.ActiveCount, read.ExemptCount, masks));
    }

    // The zeros that complete the last block (whether they are zeros), then the table.
    private static async Task<(bool PaddingValid, byte[] Table)> ReadPaddingAndTableAsync(Stream file, BinaryDayLayout layout,
        BlockTableBuilder blocks, byte[] buffer, CancellationToken cancellationToken)
    {
        var paddingLength = (int)(layout.TableOffset - layout.MasksEnd);
        await ReadAsync(file, blocks, buffer, paddingLength, cancellationToken).ConfigureAwait(false);
        var paddingValid = BlockTable.IsPadding(buffer.AsSpan(0, paddingLength));
        var table = new byte[layout.TableLength];
        await file.ReadExactlyAsync(table.AsMemory(), cancellationToken).ConfigureAwait(false);
        return (paddingValid, table);
    }

    internal static WhiteListFlatFileNotSortedError NotSorted(WhiteListFlatFileList list, SortedHashScanner scanner)
        => new("A list of the flat file isn't strictly ascending.", list, scanner.FirstUnsortedIndex);

    private static OpenUrzednikResult<BinaryDayInfo> Fail(OpenUrzednikError error) => new(error);

    /// <summary>
    /// The header's checksum against the header and the table: <see langword="null"/> when it matches, else the mismatch with
    /// <paramref name="message"/>. The disk store's opening checks it too.
    /// </summary>
    internal static WhiteListFlatFileChecksumMismatchError? CheckHeaderChecksum(ReadOnlySpan<byte> header, ReadOnlySpan<byte> table, string message)
    {
        Span<byte> actual = stackalloc byte[BinaryDayFormat.ChecksumLength];
        BlockTable.Checksum(header, table, actual);
        var expected = header.Slice(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength);
        return expected.SequenceEqual(actual)
            ? null
            : new WhiteListFlatFileChecksumMismatchError(message, "XXH128", Convert.ToHexStringLower(expected), Convert.ToHexStringLower(actual));
    }

    // The header's checksum of the header and the table, then each block against the table: the first block that differs.
    private static OpenUrzednikError? CheckChecksums(byte[] header, byte[] table, BlockTableBuilder blocks)
    {
        var mismatch = CheckHeaderChecksum(header, table, "The binary day file's header and block table don't match their XXH128.");
        if (mismatch is not null)
            return mismatch;

        for (var block = 0; block < blocks.Count; block++)
        {
            if (blocks[block] != BlockTable.Entry(table, block))
                return new WhiteListFlatFileBlockDamagedError("A block of the binary day file doesn't match its checksum.", BlockTable.Offset(block));
        }

        return null;
    }

    // The first problem of the lists, in the order the errors are reported: each list's order, then each index.
    private static OpenUrzednikError? CheckLists(SortedHashScanner active, SortedHashScanner exempt, bool activeIndexValid, bool exemptIndexValid)
    {
        if (!active.IsSorted)
            return NotSorted(WhiteListFlatFileList.Active, active);
        if (!exempt.IsSorted)
            return NotSorted(WhiteListFlatFileList.Exempt, exempt);
        if (!activeIndexValid)
            return new WhiteListFlatFileHeaderInvalidError("The binary day file's index doesn't match its list.", "activeIndex");
        if (!exemptIndexValid)
            return new WhiteListFlatFileHeaderInvalidError("The binary day file's index doesn't match its list.", "exemptIndex");
        return null;
    }

    private static async ValueTask ScanListAsync(Stream file, long count, SortedHashScanner scanner, BlockTableBuilder blocks, byte[] buffer,
        CancellationToken cancellationToken)
    {
        var remaining = count * WhiteListFlatFileHash.Size;
        while (remaining != 0)
        {
            var length = (int)Math.Min(buffer.Length, remaining);
            await ReadAsync(file, blocks, buffer, length, cancellationToken).ConfigureAwait(false);
            scanner.Add(buffer.AsSpan(0, length));
            remaining -= length;
        }
    }

    private static async ValueTask<bool> CheckIndexAsync(Stream file, SortedHashScanner scanner, BlockTableBuilder blocks, byte[] buffer,
        byte[] expected, CancellationToken cancellationToken)
    {
        await ReadAsync(file, blocks, buffer, BinaryDayFormat.IndexLength, cancellationToken).ConfigureAwait(false);
        scanner.WriteIndex(expected);
        return buffer.AsSpan(0, BinaryDayFormat.IndexLength).SequenceEqual(expected);
    }

    // Reads the next `length` bytes of the blocks into the buffer's start and adds them to the table being built.
    private static async ValueTask ReadAsync(Stream file, BlockTableBuilder blocks, byte[] buffer, int length, CancellationToken cancellationToken)
    {
        await file.ReadExactlyAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
        blocks.Append(buffer.AsSpan(0, length));
    }

    // The masks as strings, or null when one isn't a valid mask.
    private static string[]? ReadMasks(byte[] buffer, int count)
    {
        var masks = new string[count];
        for (var i = 0; i < count; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(buffer.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return null;
            masks[i] = Encoding.ASCII.GetString(buffer, offset, BinaryDayFormat.MaskLength);
        }

        return masks;
    }
}
