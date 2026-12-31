namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipFileListTest
{
    // valid.7z's packed file list starts 1,652 bytes after the start header, right after the data.
    private const ulong FileListPosition = 1652;

    // valid.7z's data coder: LZMA2 (flags 0x21, id 21), one property byte: 0, a 4 KiB dictionary (7-Zip shrinks it for small files).
    private static readonly byte[] Lzma2Coder = [0x21, 0x21, 0x01, 0x00];

    // The start of valid.7z's unpacked file list, up to kSubStreamsInfo: kHeader, kMainStreamsInfo, kPackInfo (position 0, one stream,
    // kSize 1,652 [86 74], kEnd), kUnPackInfo, kFolder, one folder, not external, one coder (LZMA2), kCodersUnPackSize 2,962 [8b 92],
    // kEnd, kSubStreamsInfo.
    private static readonly byte[] Valid =
        [0x01, 0x04, 0x06, 0x00, 0x01, 0x09, 0x86, 0x74, 0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, 0x21, 0x21, 0x01, 0x00, 0x0C, 0x8B, 0x92, 0x00, 0x08];

    // A file list of valid.7z's layout with the given fields.
    private static byte[] Build(ulong packPosition = 0, ulong packSize = FileListPosition, byte[]? coder = null, byte next = 0x08)
        => [0x01, 0x04, 0x06, .. SevenZipPackedHeaderTest.Encode(packPosition), 0x01, 0x09, .. SevenZipPackedHeaderTest.Encode(packSize), 0x00, 0x07,
            0x0B, 0x01, 0x00, 0x01, .. coder ?? Lzma2Coder, 0x0C, .. SevenZipPackedHeaderTest.Encode(2962), 0x00, next];

    // An LZMA coder with the given dictionary size.
    private static byte[] LzmaWithDictionary(uint dictionary)
        => [0x23, 0x03, 0x01, 0x01, 0x05, 0x5D, (byte)dictionary, (byte)(dictionary >> 8), (byte)(dictionary >> 16), (byte)(dictionary >> 24)];
}
