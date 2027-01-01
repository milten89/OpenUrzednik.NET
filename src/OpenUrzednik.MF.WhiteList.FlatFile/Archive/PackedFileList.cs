using System.Buffers.Binary;
using System.IO.Hashing;

using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;

using static OpenUrzednik.MF.WhiteList.FlatFile.Archive.SevenZipPackedHeader;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Unpacks the archive's packed file list, which <see cref="SevenZipPackedHeader"/> accepted, so that <see cref="SevenZipFileList"/>
/// checks it before SharpCompress parses it (#576). The packed bytes are wrapped in a small 7z archive built in memory (its own start
/// header and a plain header of one LZMA folder and one entry) and read through SharpCompress's archive read API (ADR-0024), so the
/// package needs no LZMA decoder of its own; then the unpacked bytes are checked against the CRC the next header declares.
/// </summary>
/// <remarks>
/// The packed file list and the unpacked one are at most 1 MiB each (<see cref="MaxPackSize"/>, <see cref="MaxUnpackSize"/>), and
/// the LZMA dictionary at most 1 MiB (<see cref="SevenZipPackedHeader.MaxDictionary"/>); the ministry's take 127 and 174 bytes with a
/// 4 KiB dictionary (14.12.2026). The calls into SharpCompress go through <see cref="SharpCompressCalls"/>, so what it throws on a
/// damaged stream is an <see cref="ArchiveReadException"/>.
/// </remarks>
internal static class PackedFileList
{
    internal const string ShortMessage = "The flat file's archive has a packed file list shorter than it declares.";
    internal const string CrcMessage = "The flat file's archive has a packed file list that doesn't match its CRC.";

    // The wrapper's plain header around the two numbers (the packed and the unpacked size, at most 3 bytes each, as both are at most
    // 1 MiB < 2^21): kHeader, kMainStreamsInfo, kPackInfo at position 0, one stream, kSize, the packed size, kEnd; kUnpackInfo,
    // kFolder, one folder, not external, one coder: LZMA with its 5 properties; kCodersUnpackSize, the unpacked size, kEnd;
    // kSubStreamsInfo, kEnd (one stream; SharpCompress 0.50.12 needed it before kFilesInfo, 0.51.0 reads a folder without it as one
    // stream), kEnd; kFilesInfo, one file, kName of 5 bytes (not external, "h" and its terminator in UTF-16), kEnd, kEnd.
    private static ReadOnlySpan<byte> HeaderStart => [0x01, 0x04, 0x06, 0x00, 0x01, 0x09];

    private static ReadOnlySpan<byte> HeaderFolder => [0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, 0x23, 0x03, 0x01, 0x01, 0x05];

    private static ReadOnlySpan<byte> HeaderEnd => [0x00, 0x08, 0x00, 0x00, 0x05, 0x01, 0x11, 0x05, 0x00, 0x68, 0x00, 0x00, 0x00, 0x00, 0x00];

    // The start header's version: 0.4, as 7-Zip writes it.
    private static ReadOnlySpan<byte> Version => [0x00, 0x04];

    // The largest wrapper header: the parts above, 5 properties and two numbers of at most 3 bytes.
    private const int MaxHeaderLength = 6 + 11 + 5 + 1 + 15 + 3 + 3;

    /// <summary>
    /// Reads the packed file list from <paramref name="archive"/> and unpacks it: the unpacked bytes, or the message of the archive's
    /// <see cref="Core.Errors.SerializationError"/> when they are fewer than declared or don't match the CRC.
    /// </summary>
    /// <param name="archive">The whole archive, readable and seekable.</param>
    /// <param name="header">The packed header <see cref="SevenZipPackedHeader.Check"/> accepted.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <exception cref="ArchiveReadException">SharpCompress couldn't read the packed bytes.</exception>
    internal static Task<FileListResult> ReadAsync(Stream archive, PackedHeader header, CancellationToken cancellationToken)
        => ReadAsync(archive, header, Unpack, cancellationToken);

    /// <summary>
    /// Reads the packed file list as <see cref="ReadAsync(Stream, PackedHeader, CancellationToken)"/> does, unpacking the wrapper with
    /// <paramref name="unpack"/> (the wrapper, its length, the file list to fill; returns the bytes it filled): SharpCompress
    /// throws where the packed bytes end before the declared size (<c>PackedFileListTest</c>'s <c>ReadAsync</c> tests), so only a test
    /// reaches a short file list.
    /// </summary>
    internal static async Task<FileListResult> ReadAsync(Stream archive, PackedHeader header, Func<byte[], int, byte[], int> unpack,
        CancellationToken cancellationToken)
    {
        var wrapper = new byte[SevenZipStartHeader.Length + header.PackSize + MaxHeaderLength];
        archive.Position = SevenZipStartHeader.Length + (long)header.PackPosition;
        await archive.ReadExactlyAsync(wrapper.AsMemory(SevenZipStartHeader.Length, header.PackSize), cancellationToken).ConfigureAwait(false);
        var length = Wrap(wrapper, header);
        var fileList = new byte[header.UnpackSize];
        if (unpack(wrapper, length, fileList) < fileList.Length)
            return new FileListResult { Error = ShortMessage };
        if (Crc32.HashToUInt32(fileList) != header.ExpectedCrc)
            return new FileListResult { Error = CrcMessage };

        return new FileListResult { FileList = fileList };
    }

    /// <summary>The unpacked file list, or the message of the archive's error.</summary>
    internal readonly struct FileListResult
    {
        internal byte[]? FileList { get; init; }

        internal string? Error { get; init; }
    }

    /// <summary>
    /// Writes the start header and the plain header of the wrapper around the packed bytes, which are in place after the start header;
    /// returns the wrapper's length.
    /// </summary>
    internal static int Wrap(byte[] wrapper, PackedHeader header)
    {
        var plain = wrapper.AsSpan(SevenZipStartHeader.Length + header.PackSize);
        HeaderStart.CopyTo(plain);
        var length = HeaderStart.Length;
        length += WriteNumber(plain.Slice(length), (uint)header.PackSize);
        HeaderFolder.CopyTo(plain.Slice(length));
        length += HeaderFolder.Length;
        plain[length] = header.LzmaProperty;
        BinaryPrimitives.WriteUInt32LittleEndian(plain.Slice(length + 1), header.Dictionary);
        length += LzmaPropertiesLength;
        plain[length] = CodersUnpackSize;
        length += 1 + WriteNumber(plain.Slice(length + 1), (uint)header.UnpackSize);
        HeaderEnd.CopyTo(plain.Slice(length));
        length += HeaderEnd.Length;

        var start = wrapper.AsSpan(0, SevenZipStartHeader.Length);
        SevenZipStartHeader.Signature.CopyTo(start);
        Version.CopyTo(start.Slice(6));
        BinaryPrimitives.WriteUInt64LittleEndian(start.Slice(12), (ulong)header.PackSize);
        BinaryPrimitives.WriteUInt64LittleEndian(start.Slice(20), (ulong)length);
        BinaryPrimitives.WriteUInt32LittleEndian(start.Slice(28), Crc32.HashToUInt32(plain.Slice(0, length)));
        BinaryPrimitives.WriteUInt32LittleEndian(start.Slice(8), Crc32.HashToUInt32(start.Slice(12)));
        return SevenZipStartHeader.Length + header.PackSize + length;
    }

    /// <summary>
    /// Writes a 7z number of less than 2^21 (one to three bytes: the first byte's leading 1 bits count the bytes that follow, low
    /// bytes first, and its other bits hold the value's highest ones); returns the number of bytes written.
    /// </summary>
    /// <remarks>It divides where a shift would do (the JIT makes one of it for an unsigned value): the shift's <c>&gt;&gt;&gt;</c> mutant
    /// is equivalent for an unsigned value (ADR-0028).</remarks>
    internal static int WriteNumber(Span<byte> destination, uint value)
    {
        if (value < 0x80)
        {
            destination[0] = (byte)value;
            return 1;
        }

        if (value < 0x4000)
        {
            destination[0] = (byte)(0x80 | (value / 0x100));
            destination[1] = (byte)value;
            return 2;
        }

        destination[0] = (byte)(0xC0 | (value / 0x10000));
        destination[1] = (byte)value;
        destination[2] = (byte)(value / 0x100);
        return 3;
    }

    /// <summary>
    /// Opens the wrapper with SharpCompress and reads its one entry into the file list, as far as the entry goes (see
    /// <see cref="ReadToEnd"/>); returns the bytes read.
    /// </summary>
    /// <remarks>The wrapper's stream is this method's own, disposed by its <c>using</c> whether or not SharpCompress disposes it too (a
    /// second dispose of a <see cref="MemoryStream"/> does nothing), so it passes no option to leave it open; SharpCompress only reads it,
    /// so the stream is not made read-only. Either would leave an equivalent mutant (ADR-0028).</remarks>
    internal static int Unpack(byte[] wrapper, int length, byte[] fileList)
    {
        using var stream = new MemoryStream(wrapper, 0, length);
        using var sevenZip = SharpCompressCalls.Call(stream, static source => SevenZipArchive.OpenArchive(source));
        using var entry = SharpCompressCalls.Call(sevenZip, static archive => OpenFirstEntry(archive));
        return ReadToEnd(entry, fileList);
    }

    /// <summary>
    /// Reads <paramref name="entry"/> into <paramref name="fileList"/> until it returns nothing (SharpCompress ends the entry at the
    /// declared size, so the last read, of nothing, returns 0), however many bytes each read takes; returns the bytes read.
    /// </summary>
    /// <remarks>A read until the file list is full would leave an equivalent mutant of that condition (ADR-0028).</remarks>
    internal static int ReadToEnd(Stream entry, byte[] fileList)
    {
        var read = 0;
        int count;
        while ((count = SharpCompressCalls.Call((entry, fileList, read), static state => state.entry.Read(state.fileList, state.read, state.fileList.Length - state.read))) > 0)
            read += count;

        return read;
    }

    // The wrapper's one entry, opened.
    private static Stream OpenFirstEntry(IArchive archive)
    {
        using var entries = archive.Entries.GetEnumerator();
        entries.MoveNext();
        return entries.Current.OpenEntryStream();
    }
}
