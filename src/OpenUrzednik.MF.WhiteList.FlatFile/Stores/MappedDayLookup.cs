using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Stores;

/// <summary>
/// A day of <see cref="WhiteListFlatFileDiskStore"/>: its binary day file mapped into memory (ADR-0027). A lookup reads the 16-bit
/// prefix's slot of a list's index, then searches that bucket of the list (about 51 hashes in today's active list) by interpolation on the hash's
/// first eight bytes (<see cref="InterpolationSearch"/>) and binary search; the operating system's page cache keeps the pages in use and shares them between processes.
/// </summary>
/// <remarks>
/// Opening checks the header, the file's length against the counts and the masks, not the checksum: the store then checks the whole
/// file (the checksum, the sort order and the indexes) through <see cref="OpenRead"/> once per process, before the first lookup
/// (<see cref="DayDirectory"/>). The file can still change on disk while it is mapped, so every read goes through
/// <see cref="MappedView.Read"/>, which keeps it inside the file, and a bucket that an index entry puts outside its list is reported as
/// a damaged index.
/// </remarks>
internal sealed class MappedDayLookup : DayLookup
{
    // The bits of a key after the 16-bit prefix, the one the index is made of.
    private const int KeyBitsAfterPrefix = 48;

    private readonly MappedView _view;
    private readonly BinaryDayLayout _layout;

    private MappedDayLookup(WhiteListFlatFileDayInfo info, MappedView view, BinaryDayLayout layout)
        : base(info)
    {
        _view = view;
        _layout = layout;
    }

    /// <summary>
    /// Maps the day file at <paramref name="path"/> and reads its info.
    /// </summary>
    /// <param name="path">The day file.</param>
    /// <param name="day">The day its name says it holds.</param>
    /// <returns>The day, or a <see cref="WhiteListFlatFileHeaderInvalidError"/>, <see cref="WhiteListFlatFileDateMismatchError"/> or
    /// <see cref="WhiteListFlatFileCountMismatchError"/> for a file that doesn't fit its header.</returns>
    /// <exception cref="IOException">The file can't be opened or mapped (<see cref="FileNotFoundException"/> when it is gone).</exception>
    /// <exception cref="UnauthorizedAccessException">The process may not read the file.</exception>
    internal static OpenUrzednikResult<MappedDayLookup> Open(string path, DateOnly day)
        => Open(MappedView.Open(path, BinaryDayFormat.HeaderLength), day);

    /// <summary>
    /// Reads the info of a mapped day file. The lookup takes <paramref name="view"/> on success; a failure or an exception unmaps it.
    /// </summary>
    /// <param name="view">The mapped day file, or <see langword="null"/> for a file shorter than its header.</param>
    /// <param name="day">The day its name says it holds.</param>
    internal static OpenUrzednikResult<MappedDayLookup> Open(MappedView? view, DateOnly day)
    {
        using var guard = new DisposeGuard<MappedView>(view);
        if (!guard.HasValue)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file is shorter than its header.", "headerLength"));

        var opened = Read(guard.Value, day);
        if (opened.IsSuccess)
            guard.Release();
        return opened;
    }

    /// <summary>A read-only stream over the whole mapped file (<see cref="MappedView.OpenRead"/>), for the store's check of the file.</summary>
    internal Stream OpenRead() => _view.OpenRead();

    /// <summary>The mapped file's length in bytes.</summary>
    internal long FileLength => _view.Length;

    /// <summary>The mapped file's last write time (UTC), read when it was mapped (<see cref="MappedView.LastWriteTimeUtc"/>).</summary>
    internal DateTime LastWriteTimeUtc => _view.LastWriteTimeUtc;

    /// <inheritdoc />
    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP007:Don't dispose injected", Justification = "The lookup owns the view: Open hands it over on success.")]
    public override void Dispose() => _view.Dispose();

    /// <inheritdoc />
    protected override int Contains(WhiteListFlatFileList list, in WhiteListFlatFileHash hash)
    {
        Span<byte> bytes = stackalloc byte[WhiteListFlatFileHash.Size];
        hash.CopyTo(bytes);
        var prefix = (bytes[0] << 8) | bytes[1];
        long count;
        long listOffset;
        long indexOffset;
        if (list == WhiteListFlatFileList.Active)
        {
            count = Info.ActiveCount;
            listOffset = BinaryDayFormat.ActiveListOffset;
            indexOffset = _layout.ActiveIndexOffset;
        }
        else
        {
            count = Info.ExemptCount;
            listOffset = _layout.ExemptListOffset;
            indexOffset = _layout.ExemptIndexOffset;
        }

        // The bucket of the prefix: from its slot to the next slot, or to the list's end for the last slot.
        var last = prefix == BinaryDayFormat.IndexEntries - 1;
        var slot = _view.Read(indexOffset + ((long)prefix * sizeof(uint)), (last ? 1 : 2) * sizeof(uint));
        long start = BinaryPrimitives.ReadUInt32LittleEndian(slot);
        long end = last ? count : BinaryPrimitives.ReadUInt32LittleEndian(slot.Slice(sizeof(uint)));
        if (!IsBucket(start, end, count))
            return Damaged;

        var bucket = _view.Read(listOffset + (start * WhiteListFlatFileHash.Size), (int)(end - start) * WhiteListFlatFileHash.Size);
        var lowKey = BucketLowKey(prefix);
        return Search(bucket, bytes, lowKey, BucketHighKey(lowKey)) ? Found : Missing;
    }

    /// <summary>
    /// Whether [<paramref name="start"/>, <paramref name="end"/>) is a bucket of a list of <paramref name="count"/> hashes that one span
    /// can hold. A list may hold 2^26 hashes (<see cref="FlatFileLimits.MaxListCount"/>), but a span holds at most 2^25 - 1 of them, so a
    /// longer bucket is a damaged index too: no real day has one.
    /// </summary>
    internal static bool IsBucket(long start, long end, long count)
        => start <= end && end <= count && end - start <= int.MaxValue / WhiteListFlatFileHash.Size;

    [SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The new lookup goes to the caller inside the result.")]
    private static OpenUrzednikResult<MappedDayLookup> Read(MappedView view, DateOnly day)
    {
        var invalidField = BinaryDayHeader.TryRead(view.Read(0, BinaryDayFormat.HeaderLength), out var header);
        if (invalidField is not null)
            return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file has an invalid header.", invalidField));
        if (header.Date.DayNumber != day.DayNumber)
        {
            return Fail(new WhiteListFlatFileDateMismatchError("The hot store's day file holds another day than its name.", day.ToPublicDate(),
                header.Date.ToPublicDate()));
        }

        var layout = header.Layout;
        if (view.Length != layout.FileLength)
        {
            return Fail(new WhiteListFlatFileCountMismatchError("The hot store's day file's length doesn't match the counts in its header.",
                header.ActiveCount, header.ExemptCount, header.MaskCount, layout.FileLength, view.Length));
        }

        // Copied once per opening: the masks become strings of the day's info.
        var maskBytes = view.Read(layout.MasksOffset, header.MaskCount * BinaryDayFormat.MaskLength).ToArray();
        var masks = new string[header.MaskCount];
        for (var i = 0; i < masks.Length; i++)
        {
            var offset = i * BinaryDayFormat.MaskLength;
            if (!DayMasks.IsValid(maskBytes.AsSpan(offset, BinaryDayFormat.MaskLength)))
                return Fail(new WhiteListFlatFileHeaderInvalidError("The hot store's day file holds an invalid mask.", "masks"));
            masks[i] = Encoding.ASCII.GetString(maskBytes, offset, BinaryDayFormat.MaskLength);
        }

        var info = new WhiteListFlatFileDayInfo(header.Date.ToPublicDate(), header.TransformationCount, masks, header.ActiveCount, header.ExemptCount);
        return new OpenUrzednikResult<MappedDayLookup>(new MappedDayLookup(info, view, layout));
    }

    /// <summary>The lowest key (a hash's first eight bytes, big-endian) of the bucket of <paramref name="prefix"/>: the prefix, then zeros.</summary>
    internal static ulong BucketLowKey(int prefix) => (ulong)prefix << KeyBitsAfterPrefix;

    /// <summary>The highest key of the bucket whose lowest key is <paramref name="lowKey"/>: the prefix, then ones.</summary>
    internal static ulong BucketHighKey(ulong lowKey) => lowKey | ((1UL << KeyBitsAfterPrefix) - 1);

    // The bucket's hashes, 64 bytes each, are sorted by their bytes. Interpolation on the first eight bytes narrows the bucket to the range
    // that holds the key; then a lower-bound search (the first hash not below `hash`) and one comparison: no branch on equality inside the
    // loop, so no comparison has an equivalent mutant (ADR-0028).
    private static bool Search(ReadOnlySpan<byte> bucket, ReadOnlySpan<byte> hash, ulong lowKey, ulong highKey)
    {
        var (low, end) = InterpolationSearch.Narrow(default(Keys), bucket, bucket.Length / WhiteListFlatFileHash.Size, lowKey, highKey,
            BinaryPrimitives.ReadUInt64BigEndian(hash));
        var high = end;
        while (low != high)
        {
            // A bucket holds at most 2^26 hashes (FlatFileLimits), so the sum doesn't overflow.
            var middle = (int)((uint)(low + high) / 2);
            if (bucket.Slice(middle * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size).SequenceCompareTo(hash) < 0)
                low = middle + 1;
            else
                high = middle;
        }

        return low != end && bucket.Slice(low * WhiteListFlatFileHash.Size, WhiteListFlatFileHash.Size).SequenceEqual(hash);
    }

    // The keys of a bucket's bytes: each hash's first eight bytes, big-endian, as the file holds them.
    private readonly struct Keys : IHashKeys<byte>
    {
        public ulong KeyAt(ReadOnlySpan<byte> items, int index) => BinaryPrimitives.ReadUInt64BigEndian(items.Slice(index * WhiteListFlatFileHash.Size));
    }

    private static OpenUrzednikResult<MappedDayLookup> Fail(OpenUrzednikError error) => new(error);
}
