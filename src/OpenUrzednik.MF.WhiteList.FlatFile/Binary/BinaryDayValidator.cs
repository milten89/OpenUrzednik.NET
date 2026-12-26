using System.Security.Cryptography;
using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Checks a binary day file before the library uses it (ADR-0027): the header, the day, the length against the counts, the SHA-256,
/// the order of both lists, both indexes and the masks. It reads the file once, front to back.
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
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, <see cref="WhiteListFlatFileChecksumMismatchError"/> or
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

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[BufferLength];
        var active = new SortedHashScanner();
        var exempt = new SortedHashScanner();
        await ScanListAsync(file, read.ActiveCount, active, sha, buffer, cancellationToken).ConfigureAwait(false);
        await ScanListAsync(file, read.ExemptCount, exempt, sha, buffer, cancellationToken).ConfigureAwait(false);
        var expectedIndex = new byte[BinaryDayFormat.IndexLength];
        var activeIndexValid = await CheckIndexAsync(file, active, sha, buffer, expectedIndex, cancellationToken).ConfigureAwait(false);
        var exemptIndexValid = await CheckIndexAsync(file, exempt, sha, buffer, expectedIndex, cancellationToken).ConfigureAwait(false);

        var masksLength = read.MaskCount * BinaryDayFormat.MaskLength;
        await file.ReadExactlyAsync(buffer.AsMemory(0, masksLength), cancellationToken).ConfigureAwait(false);
        sha.AppendData(buffer, 0, masksLength);
        var masks = ReadMasks(buffer, read.MaskCount);

        sha.AppendData(header, 0, BinaryDayFormat.ChecksumOffset);
        var actualChecksum = sha.GetHashAndReset();
        var expectedChecksum = header.AsSpan(BinaryDayFormat.ChecksumOffset, BinaryDayFormat.ChecksumLength);
        if (!expectedChecksum.SequenceEqual(actualChecksum))
        {
            return Fail(new WhiteListFlatFileChecksumMismatchError("The binary day file doesn't match its SHA-256.", "SHA-256",
                Convert.ToHexStringLower(expectedChecksum), Convert.ToHexStringLower(actualChecksum)));
        }

        var listError = CheckLists(active, exempt, activeIndexValid, exemptIndexValid);
        if (listError is not null)
            return Fail(listError);
        if (masks is null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The binary day file holds an invalid mask.", "masks"));

        return new OpenUrzednikResult<BinaryDayInfo>(
            new BinaryDayInfo(read.Date, read.TransformationCount, read.ActiveCount, read.ExemptCount, masks));
    }

    internal static WhiteListFlatFileNotSortedError NotSorted(WhiteListFlatFileList list, SortedHashScanner scanner)
        => new("A list of the flat file isn't strictly ascending.", list, scanner.FirstUnsortedIndex);

    private static OpenUrzednikResult<BinaryDayInfo> Fail(OpenUrzednikError error) => new(error);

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

    private static async ValueTask ScanListAsync(Stream file, long count, SortedHashScanner scanner, IncrementalHash sha, byte[] buffer,
        CancellationToken cancellationToken)
    {
        var remaining = count * WhiteListFlatFileHash.Size;
        while (remaining != 0)
        {
            var length = (int)Math.Min(buffer.Length, remaining);
            await file.ReadExactlyAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            sha.AppendData(buffer, 0, length);
            scanner.Add(buffer.AsSpan(0, length));
            remaining -= length;
        }
    }

    private static async ValueTask<bool> CheckIndexAsync(Stream file, SortedHashScanner scanner, IncrementalHash sha, byte[] buffer,
        byte[] expected, CancellationToken cancellationToken)
    {
        await file.ReadExactlyAsync(buffer.AsMemory(0, BinaryDayFormat.IndexLength), cancellationToken).ConfigureAwait(false);
        sha.AppendData(buffer, 0, BinaryDayFormat.IndexLength);
        scanner.WriteIndex(expected);
        return buffer.AsSpan(0, BinaryDayFormat.IndexLength).SequenceEqual(expected);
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
