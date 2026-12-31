using static OpenUrzednik.MF.WhiteList.FlatFile.Archive.SevenZipPackedHeader;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Archive;

/// <summary>
/// Hardening: checks the start of the unpacked file list (<see cref="PackedFileList"/>) before SharpCompress parses it (#576). The
/// ministry's layout is exactly this: <c>kHeader</c>, <c>kMainStreamsInfo</c> (so no <c>kAdditionalStreamsInfo</c>), one packed
/// stream that ends before the packed file list starts, one folder of one simple coder, LZMA2 (id <c>21</c>, one property byte) or
/// LZMA (id <c>03 01 01</c>, 5 property bytes), with a dictionary of at most <see cref="MaxDictionary"/>, its unpacked size and the end
/// of the folder's information, then the entries' streams (<c>kSubStreamsInfo</c>) or the end of the streams' information. What
/// follows (the entries' sizes, CRCs, names and times) is left to SharpCompress, whose entries the decoder checks.
/// </summary>
/// <remarks>
/// Every failure is another layout than the ministry's, which <see cref="WhiteListFlatFileOptions.AcceptOtherArchiveLayouts"/> lets
/// through: the parser can't tell a damaged file list from one of another layout, and the list's CRC (<see cref="PackedFileList"/>)
/// has already caught damage on the way. It reads only the bytes it was given and allocates nothing.
/// </remarks>
internal static class SevenZipFileList
{
    /// <summary>The largest dictionary of the data accepted: 64 MiB; the ministry's is 32 MiB (14.12.2026).</summary>
    internal const uint MaxDictionary = 64 << 20;

    /// <summary>
    /// The largest LZMA2 property byte accepted: 28, a dictionary of <c>(2 | 28 &amp; 1) &lt;&lt; (28 / 2 + 11)</c> bytes, 64 MiB
    /// (LZMA2 encodes the dictionary in one byte, 40 standing for 4 GiB - 1).
    /// </summary>
    internal const int MaxLzma2Property = 28;

    internal const string LayoutMessage = "The flat file's archive has a file list of another layout than the ministry's.";
    internal const string MethodMessage = "The flat file's archive packs its data in another way than the ministry's.";
    internal const string DictionaryMessage = "The flat file's archive packs its data with a dictionary larger than the limit.";

    private const byte Header = 0x01;
    private const byte MainStreamsInfo = 0x04;
    private const byte SubStreamsInfo = 0x08;

    /// <summary>LZMA2's id in a 7z folder.</summary>
    private const byte Lzma2Id = 0x21;

    /// <summary>The flags of an LZMA2 coder: a 1-byte id with properties.</summary>
    private const int Lzma2Flags = 0x21;

    /// <summary>
    /// Checks the unpacked file list of an archive whose packed file list starts <paramref name="fileListPosition"/> bytes after the
    /// start header; null when it has the ministry's layout, else the message of the refusal.
    /// </summary>
    /// <param name="fileList">The unpacked file list, whose CRC matched.</param>
    /// <param name="fileListPosition">Where the packed file list starts, after the start header: the data must end there or before.</param>
    internal static string? Check(ReadOnlySpan<byte> fileList, ulong fileListPosition)
    {
        var reader = new Reader(fileList);
        reader.Expect(Header);
        reader.Expect(MainStreamsInfo);
        var folder = reader.Folder();   // its unpacked size is the data's: the decoder checks the entries' sizes
        reader.Expect(End);             // of the folder's information
        var next = reader.Byte();
        if (reader.Failed || (next != SubStreamsInfo && next != End) || !folder.EndsBy(fileListPosition))
            return LayoutMessage;

        // The data's coder: LZMA2 or LZMA, with a dictionary of at most MaxDictionary.
        if (folder.Flags == Lzma2Flags && folder.Id[0] == Lzma2Id && folder.Properties.Length == 1)
            return folder.Properties[0] <= MaxLzma2Property ? null : DictionaryMessage;
        if (!folder.IsLzma)
            return MethodMessage;

        return folder.LzmaDictionary <= MaxDictionary ? null : DictionaryMessage;
    }
}
