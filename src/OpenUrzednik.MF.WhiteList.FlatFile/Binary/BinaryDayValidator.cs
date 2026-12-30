using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Binary;

/// <summary>
/// Checks a binary day file before the library uses it (ADR-0027): the header, the day, the length against the counts, the header's
/// checksum of the header and the block table, every block against the table (#506), the order of both lists, both indexes and the
/// masks. It reads the file once, front to back, and builds the table from the bytes it reads. With a second thread the structural
/// checks (the order, the indexes, the masks, the padding) of one read run on the thread pool while the block checksums of the same
/// bytes run on the caller's thread and the next read is under way (#485); both paths report the same errors for the same file.
/// </summary>
internal static class BinaryDayValidator
{
    private const int BufferLength = BinaryDayFormat.IndexLength;
    private const string HeaderChecksumMessage = "The binary day file's header and block table don't match their XXH128.";

    /// <summary>
    /// Checks the file from its start.
    /// </summary>
    /// <param name="file">The whole file, readable and seekable (its <see cref="Stream.Length"/> is checked), positioned at its start.</param>
    /// <param name="expectedDate">The day the caller asked for.</param>
    /// <param name="secondThread">Whether the structural checks run on a second thread while the block checksums run (it costs a second read
    /// buffer); <c>ProfileDefaults.ValidatorSecondThread</c>. When the call ends, no work is left running on either path.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The day's info, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/>,
    /// <see cref="WhiteListFlatFileCountMismatchError"/>, <see cref="WhiteListFlatFileChecksumMismatchError"/> (the header and the table),
    /// <see cref="WhiteListFlatFileBlockDamagedError"/> (the first block that doesn't match the table) or
    /// <see cref="WhiteListFlatFileNotSortedError"/>.</returns>
    /// <exception cref="IOException">The file can't be read.</exception>
    internal static async Task<OpenUrzednikResult<BinaryDayInfo>> ValidateAsync(Stream file, DateOnly expectedDate, bool secondThread,
        CancellationToken cancellationToken)
    {
        var header = new byte[BinaryDayFormat.HeaderLength];
        var headerRead = await ReadHeaderAsync(file, header, expectedDate, cancellationToken).ConfigureAwait(false);
        if (headerRead.IsFailure)
            return OpenUrzednikResult.Failure<BinaryDayInfo>(headerRead.Errors);

        var read = headerRead.Value;
        var layout = read.Layout;
        var blocks = new BlockTableBuilder((int)layout.BlockCount);
        var checks = new StructuralChecks(read.MaskCount);
        var pass = new ReadPass(file, blocks, checks.Check, secondThread);
        var table = await pass.RunAsync(running => ReadBodyAsync(file, read, running, cancellationToken)).ConfigureAwait(false);

        var checksumError = CheckChecksums(header, table, blocks);
        if (checksumError is not null)
            return Fail(checksumError);
        if (!checks.PaddingValid)
            return Fail(PaddingInvalid());

        var listError = CheckLists(checks);
        if (listError is not null)
            return Fail(listError);
        if (checks.Masks is null)
            return Fail(MasksInvalid());

        return new OpenUrzednikResult<BinaryDayInfo>(
            new BinaryDayInfo(read.Date, read.TransformationCount, read.ActiveCount, read.ExemptCount, checks.Masks));
    }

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

    // The header, the day and the length against the counts, from the file's start: the header's fields (its bytes in `header`), or the
    // first problem.
    private static async Task<OpenUrzednikResult<BinaryDayHeader>> ReadHeaderAsync(Stream file, byte[] header, DateOnly expectedDate,
        CancellationToken cancellationToken)
    {
        var actualLength = file.Length;
        if (actualLength < BinaryDayFormat.HeaderLength)
            return HeaderFailed(new WhiteListFlatFileHeaderInvalidError("The binary day file is shorter than its header.", "headerLength"));

        await file.ReadExactlyAsync(header.AsMemory(), cancellationToken).ConfigureAwait(false);
        var invalidField = BinaryDayHeader.TryRead(header, out var read);
        if (invalidField is not null)
            return HeaderFailed(new WhiteListFlatFileHeaderInvalidError("The binary day file's header is invalid.", invalidField));
        if (read.Date.DayNumber != expectedDate.DayNumber)
        {
            return HeaderFailed(new WhiteListFlatFileDateMismatchError("The binary day file holds another day than the one requested.",
                expectedDate.ToPublicDate(), read.Date.ToPublicDate()));
        }

        var expectedLength = read.Layout.FileLength;
        if (actualLength != expectedLength)
        {
            return HeaderFailed(new WhiteListFlatFileCountMismatchError("The binary day file's length doesn't match the counts in its header.",
                read.ActiveCount, read.ExemptCount, read.MaskCount, expectedLength, actualLength));
        }

        return new OpenUrzednikResult<BinaryDayHeader>(read);
    }

    private static OpenUrzednikResult<BinaryDayHeader> HeaderFailed(OpenUrzednikError error) => new(error);

    private static WhiteListFlatFileHeaderInvalidError PaddingInvalid()
        => new("The binary day file holds other bytes than zeros before its block table.", "padding");

    private static WhiteListFlatFileHeaderInvalidError MasksInvalid() => new("The binary day file holds an invalid mask.", "masks");

    // Everything after the header in file order, each region through the pass; the block table, which no block covers, is read last.
    private static async Task<byte[]> ReadBodyAsync(Stream file, BinaryDayHeader header, ReadPass pass, CancellationToken cancellationToken)
    {
        var layout = header.Layout;
        await pass.ReadListAsync(Region.Active, header.ActiveCount * WhiteListFlatFileHash.Size, cancellationToken).ConfigureAwait(false);
        await pass.ReadListAsync(Region.Exempt, header.ExemptCount * WhiteListFlatFileHash.Size, cancellationToken).ConfigureAwait(false);
        await pass.ReadChunkAsync(Region.ActiveIndex, BinaryDayFormat.IndexLength, cancellationToken).ConfigureAwait(false);
        await pass.ReadChunkAsync(Region.ExemptIndex, BinaryDayFormat.IndexLength, cancellationToken).ConfigureAwait(false);
        await pass.ReadChunkAsync(Region.Masks, header.MaskCount * BinaryDayFormat.MaskLength, cancellationToken).ConfigureAwait(false);

        // The zeros that complete the last block (whether they are zeros), then the table.
        await pass.ReadChunkAsync(Region.Padding, (int)(layout.TableOffset - layout.MasksEnd), cancellationToken).ConfigureAwait(false);
        var table = new byte[layout.TableLength];
        await file.ReadExactlyAsync(table.AsMemory(), cancellationToken).ConfigureAwait(false);
        return table;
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
        var mismatch = CheckHeaderChecksum(header, table, HeaderChecksumMessage);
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
    private static OpenUrzednikError? CheckLists(StructuralChecks checks)
    {
        if (!checks.Active.IsSorted)
            return NotSorted(WhiteListFlatFileList.Active, checks.Active);
        if (!checks.Exempt.IsSorted)
            return NotSorted(WhiteListFlatFileList.Exempt, checks.Exempt);
        if (!checks.ActiveIndexValid)
            return new WhiteListFlatFileHeaderInvalidError("The binary day file's index doesn't match its list.", "activeIndex");
        if (!checks.ExemptIndexValid)
            return new WhiteListFlatFileHeaderInvalidError("The binary day file's index doesn't match its list.", "exemptIndex");
        return null;
    }

    internal enum Region
    {
        Active,
        Exempt,
        ActiveIndex,
        ExemptIndex,
        Masks,
        Padding,
    }

    // The structural checks of the bytes as they stream by, in file order: one thread at a time touches it, so the state needs no lock;
    // the second thread's chunks run one after another, each started after the one before it ended.
    private sealed class StructuralChecks(int maskCount)
    {
        private readonly byte[] _expectedIndex = new byte[BinaryDayFormat.IndexLength];

        internal SortedHashScanner Active { get; } = new();

        internal SortedHashScanner Exempt { get; } = new();

        internal bool ActiveIndexValid { get; private set; }

        internal bool ExemptIndexValid { get; private set; }

        internal bool PaddingValid { get; private set; }

        /// <summary>The masks as strings, or null when one isn't a valid mask.</summary>
        internal string[]? Masks { get; private set; }

        internal void Check(Region region, byte[] buffer, int length)
        {
            switch (region)
            {
                case Region.Active:
                    Active.Add(buffer.AsSpan(0, length));
                    break;
                case Region.Exempt:
                    Exempt.Add(buffer.AsSpan(0, length));
                    break;
                case Region.ActiveIndex:
                    ActiveIndexValid = IndexMatches(Active, buffer);
                    break;
                case Region.ExemptIndex:
                    ExemptIndexValid = IndexMatches(Exempt, buffer);
                    break;
                case Region.Masks:
                    Masks = ReadMasks(buffer, maskCount);
                    break;
                default:
                    PaddingValid = BlockTable.IsPadding(buffer.AsSpan(0, length));
                    break;
            }
        }

        private bool IndexMatches(SortedHashScanner scanner, byte[] buffer)
        {
            scanner.WriteIndex(_expectedIndex);
            return buffer.AsSpan(0, BinaryDayFormat.IndexLength).SequenceEqual(_expectedIndex);
        }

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

    // Reads the file's regions in chunks of at most one buffer. Each chunk goes to the block table, which is the checksum, and to the
    // structural checks. With a second thread the checks of a chunk run on the thread pool while the caller's thread feeds the table
    // and the next chunk is read into the other buffer; a chunk's checks start when the previous chunk's have ended, so they see the
    // bytes in order, and the buffer the next read fills is one no check uses.
    internal sealed class ReadPass
    {
        private readonly Stream _file;
        private readonly BlockTableBuilder _blocks;
        private readonly Action<Region, byte[], int> _check;
        private readonly byte[][] _buffers;
        private readonly bool _secondThread;
        private int _turn;
        private Task _pending = Task.CompletedTask;

        /// <param name="file">The stream to read.</param>
        /// <param name="blocks">The block table that gets every chunk.</param>
        /// <param name="check">The structural check of a chunk (the region, the buffer and the number of its bytes that were read).</param>
        /// <param name="secondThread">Whether the checks run on the thread pool.</param>
        internal ReadPass(Stream file, BlockTableBuilder blocks, Action<Region, byte[], int> check, bool secondThread)
        {
            _file = file;
            _blocks = blocks;
            _check = check;
            _secondThread = secondThread;

            // Stryker disable once Conditional : equivalent, the mutant allocates the second buffer also without a second thread, which never uses it (memory only)
            _buffers = secondThread ? [new byte[BufferLength], new byte[BufferLength]] : [new byte[BufferLength]];
        }

        /// <summary>Reads a list of hashes, in chunks of at most one buffer; nothing when it is empty.</summary>
        internal async ValueTask ReadListAsync(Region region, long count, CancellationToken cancellationToken)
        {
            var remaining = count;
            while (remaining != 0)
            {
                var length = (int)Math.Min(BufferLength, remaining);
                await ReadChunkAsync(region, length, cancellationToken).ConfigureAwait(false);
                remaining -= length;
            }
        }

        /// <summary>
        /// Runs <paramref name="read"/> on this pass, then waits for the last chunk's checks and throws what they threw. A failed read or a
        /// cancellation leaves no structural check running when this method returns.
        /// </summary>
        internal async Task<T> RunAsync<T>(Func<ReadPass, Task<T>> read)
        {
            try
            {
                var result = await read(this).ConfigureAwait(false);
                await FinishAsync().ConfigureAwait(false);
                return result;
            }
            finally
            {
                await StopAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Waits for the last chunk's checks; throws what they threw.</summary>
        internal Task FinishAsync() => _pending;

        /// <summary>Waits until no check is running, whether the pass finished or failed, and throws nothing.</summary>
        internal Task StopAsync() => Task.WhenAny(_pending);

        /// <summary>Reads a region that is checked whole (an index, the masks, the padding: each fits one buffer), also when it is empty.</summary>
        internal async ValueTask ReadChunkAsync(Region region, int length, CancellationToken cancellationToken)
        {
            var buffer = _buffers[_turn];
            await _file.ReadExactlyAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            if (!_secondThread)
            {
                _blocks.Append(buffer.AsSpan(0, length));
                _check(region, buffer, length);
                return;
            }

            _turn ^= 1;
            await _pending.ConfigureAwait(false);
            _pending = Task.Run(() => _check(region, buffer, length), CancellationToken.None);
            _blocks.Append(buffer.AsSpan(0, length));
        }
    }
}
