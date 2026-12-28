using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/> read with file reads (<see cref="WhiteListFlatFileReadMethod.RandomAccess"/>,
/// ADR-0027): the two prefix indexes (256 KB each) are read once into memory, and a lookup then reads one bucket of the list it searches
/// (about 51 hashes in today's active list) with one positioned read and searches it like <see cref="MappedDayLookup"/> does. A bucket
/// of no hashes reads nothing. Nothing is mapped, so the day file's pages cost the process nothing beyond the page cache's own, which
/// counts against a container's memory limit only while it holds them and can always be dropped.
/// </summary>
/// <remarks>
/// <para>
/// Opening checks the header, the file's length against the counts and the masks, not the checksum: the store then checks the whole
/// file (the checksum, the sort order and the indexes) through <see cref="OpenRead"/> once per process, before the first lookup
/// (<see cref="DayDirectory"/>). The file can still change on disk while it is open, so a bucket that an index entry puts outside its
/// list is reported as a damaged index, and a read that finds the file shorter than it was opened throws
/// <see cref="EndOfStreamException"/>.
/// </para>
/// <para>
/// Every read of the file's bytes goes through <see cref="ReadBucket"/> and <see cref="ReadIndex"/>, which read a range into a buffer
/// before the lookup uses it: the one place a check of the bytes (a block checksum) can wrap the read path.
/// </para>
/// </remarks>
internal sealed class RandomAccessDayLookup : FileDayLookup
{
    // The index is read in chunks of this many entries (16 KiB): IndexEntries is a multiple of it.
    private const int ChunkEntries = 4096;

    private readonly PositionedFile _file;
    private readonly BinaryDayLayout _layout;
    private readonly uint[] _activeIndex;
    private readonly uint[] _exemptIndex;

    private RandomAccessDayLookup(WhiteListFlatFileDayInfo info, PositionedFile file, BinaryDayLayout layout, uint[] activeIndex, uint[] exemptIndex)
        : base(info)
    {
        _file = file;
        _layout = layout;
        _activeIndex = activeIndex;
        _exemptIndex = exemptIndex;
    }

    /// <summary>The pool the lookups rent their bucket buffers from; tests count what they rent and return.</summary>
    internal ArrayPool<byte> Buffers { get; set; } = ArrayPool<byte>.Shared;

    /// <inheritdoc />
    internal override long FileLength => _file.Length;

    /// <inheritdoc />
    internal override DateTime LastWriteTimeUtc => _file.LastWriteTimeUtc;

    /// <summary>
    /// Opens the day file at <paramref name="path"/> and reads its info and both prefix indexes.
    /// </summary>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/> or
    /// <see cref="WhiteListFlatFileCountMismatchError"/> for a file that doesn't fit its header.</returns>
    /// <exception cref="IOException">The file can't be opened or read (<see cref="FileNotFoundException"/> when it is gone,
    /// <see cref="EndOfStreamException"/> when it is shorter than its header says).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<RandomAccessDayLookup> Open(string path, DateOnly day)
        => Open(PositionedFile.Open(path, BinaryDayFormat.HeaderLength), day);

    /// <summary>
    /// Reads the info and the indexes of an open day file. The lookup takes <paramref name="file"/> on success; a failure or an
    /// exception closes it.
    /// </summary>
    /// <param name="file">The open day file, or <see langword="null"/> for a file shorter than its header.</param>
    /// <param name="day">The day its name says it holds.</param>
    internal static OpenUrzednikResult<RandomAccessDayLookup> Open(PositionedFile? file, DateOnly day)
    {
        using var guard = new DisposeGuard<PositionedFile>(file);
        if (!guard.HasValue)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file is shorter than its header.", "headerLength"));

        var opened = Read(guard.Value, day);
        if (opened.IsSuccess)
            guard.Release();
        return opened;
    }

    /// <inheritdoc />
    internal override Stream OpenRead() => _file.OpenSequential();

    /// <inheritdoc />
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The lookup owns the file: Open hands it over on success.")]
    public override void Dispose() => _file.Dispose();

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = (bytes[0] << 8) | bytes[1];
        long count;
        long listOffset;
        uint[] index;
        if (list == WhiteListFlatFileList.Active)
        {
            count = Info.ActiveCount;
            listOffset = BinaryDayFormat.ActiveListOffset;
            index = _activeIndex;
        }
        else
        {
            count = Info.ExemptCount;
            listOffset = _layout.ExemptListOffset;
            index = _exemptIndex;
        }

        // The bucket of the prefix: from its slot to the next slot, or to the list's end for the last slot.
        long start = index[prefix];
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        long end = last ? count : index[prefix + 1];
        if (!MappedDayLookup.IsBucket(start, end, count))
            return Damaged;

        // An empty bucket reads nothing.
        if (start == end)
            return Missing;

        var length = (int)(end - start) * WhiteListFlatFileHash.Size;
        var buffer = Buffers.Rent(length);
        try
        {
            ReadBucket(listOffset + (start * WhiteListFlatFileHash.Size), buffer, length);
            var lowKey = MappedDayLookup.BucketLowKey(prefix);
            return MappedDayLookup.Search(buffer.AsSpan(0, length), bytes, lowKey, MappedDayLookup.BucketHighKey(lowKey)) ? Found : Missing;
        }
        finally
        {
            Buffers.Return(buffer);
        }
    }

    // The bytes [offset, offset + length) of a list into the buffer.
    private void ReadBucket(long offset, byte[] buffer, int length) => _file.ReadExactly(offset, buffer, length);

    // A list's prefix index, from the day file at `offset`, in chunks of a buffer of its own: opening allocates, lookups don't.
    private static uint[] ReadIndex(PositionedFile file, long offset)
    {
        var index = new uint[BinaryDayFormat.IndexEntries];
        var chunk = new byte[ChunkEntries * sizeof(uint)];
        for (var first = 0; first < index.Length; first += ChunkEntries)
        {
            file.ReadExactly(offset + ((long)first * sizeof(uint)), chunk, chunk.Length);
            for (var i = 0; i < ChunkEntries; i++)
                index[first + i] = BinaryPrimitives.ReadUInt32LittleEndian(chunk.AsSpan(i * sizeof(uint)));
        }

        return index;
    }

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The new lookup goes to the caller inside the result.")]
    private static OpenUrzednikResult<RandomAccessDayLookup> Read(PositionedFile file, DateOnly day)
    {
        var headerBytes = new byte[BinaryDayFormat.HeaderLength];
        file.ReadExactly(0, headerBytes, headerBytes.Length);
        var invalidField = BinaryDayHeader.TryRead(headerBytes, out var header);
        if (invalidField is not null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file has an invalid header.", invalidField));
        if (header.Date.DayNumber != day.DayNumber)
        {
            return Fail(new WhiteListFlatFileDateMismatchError("The hot store's day file holds another day than its name.", day.ToPublicDate(),
                header.Date.ToPublicDate()));
        }

        var layout = header.Layout;
        if (file.Length != layout.FileLength)
        {
            return Fail(new WhiteListFlatFileCountMismatchError("The hot store's day file's length doesn't match the counts in its header.",
                header.ActiveCount, header.ExemptCount, header.MaskCount, layout.FileLength, file.Length));
        }

        // Copied once per opening: the masks become strings of the day's info.
        var maskBytes = new byte[header.MaskCount * BinaryDayFormat.MaskLength];
        file.ReadExactly(layout.MasksOffset, maskBytes, maskBytes.Length);
        var masks = new string[header.MaskCount];
        for (var i = 0; i < masks.Length; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(maskBytes.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds an invalid mask.", "masks"));
            masks[i] = Encoding.ASCII.GetString(maskBytes, offset, BinaryDayFormat.MaskLength);
        }

        var info = new WhiteListFlatFileDayInfo(header.Date.ToPublicDate(), header.TransformationCount, masks, header.ActiveCount, header.ExemptCount);
        var activeIndex = ReadIndex(file, layout.ActiveIndexOffset);
        var exemptIndex = ReadIndex(file, layout.ExemptIndexOffset);
        return new OpenUrzednikResult<RandomAccessDayLookup>(new RandomAccessDayLookup(info, file, layout, activeIndex, exemptIndex));
    }

    private static OpenUrzednikResult<RandomAccessDayLookup> Fail(OpenUrzednikError error) => new(error);
}
