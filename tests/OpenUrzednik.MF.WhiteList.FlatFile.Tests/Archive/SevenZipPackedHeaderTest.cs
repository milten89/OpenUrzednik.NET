using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipPackedHeaderTest
{
    // valid.7z's packed file list: at 1,652 bytes after the start header, 113 bytes, ending where the next header starts.
    internal const ulong ValidPackPosition = 1652;
    private const ulong ValidPackSize = 113;
    private const ulong ValidOffset = ValidPackPosition + ValidPackSize;

    // valid.7z's next header up to its unpacked size: kEncodedHeader, kPackInfo (position 0x3486 [86 74], one stream, kSize 0x71,
    // kEnd), kUnPackInfo, kFolder, one folder, not external, one coder: flags 0x23 (a 3-byte id with properties), LZMA (03 01 01),
    // 5 bytes of properties (0x5D and a 4 KiB dictionary), kCodersUnPackSize.
    private static readonly byte[] Prefix =
    [
        0x17, 0x06, 0x86, 0x74, 0x01, 0x09, 0x71, 0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, 0x23, 0x03, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00,
        0x00, 0x0C,
    ];

    // What follows the unpacked size in valid.7z: kCRC, all defined, the CRC, kEnd, kEnd.
    private static readonly byte[] Suffix = [0x0A, 0x01, 0x3D, 0xAC, 0x3B, 0x3B, 0x00, 0x00];

    // valid.7z's coder: flags, id, the properties' length, the properties.
    private static readonly byte[] LzmaCoder = [0x23, 0x03, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00];

    // The coder's flags in Prefix.
    private const int FlagsIndex = 13;

    // A packed header like valid.7z's, with the given unpacked size.
    private static byte[] Encoded(ulong unpackSize) => [.. Prefix, .. Encode(unpackSize), .. Suffix];

    // A packed header of valid.7z's layout with the given fields.
    private static byte[] Build(ulong packPosition = ValidPackPosition, ulong packSize = ValidPackSize, byte[]? coder = null, ulong unpackSize = 158,
        byte[]? suffix = null)
        => [0x17, 0x06, .. Encode(packPosition), 0x01, 0x09, .. Encode(packSize), 0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, .. coder ?? LzmaCoder, 0x0C,
            .. Encode(unpackSize), .. suffix ?? Suffix];

    // An LZMA coder with the given dictionary size.
    private static byte[] LzmaWithDictionary(uint dictionary)
        => [0x23, 0x03, 0x01, 0x01, 0x05, 0x5D, (byte)dictionary, (byte)(dictionary >> 8), (byte)(dictionary >> 16), (byte)(dictionary >> 24)];

    // The check of a whole next header that starts `offset` bytes after the start header (valid.7z's by default).
    private static SevenZipPackedHeader.PackedHeader Check(byte[] header, ulong offset = ValidOffset)
        => SevenZipPackedHeader.Check(header, header.Length, offset);

    // A 7z number, written independently of the reader: n extra bytes take n leading 1 bits in the first byte, then a 0 bit (n < 8),
    // and the first byte's other bits hold the value's highest ones.
    internal static byte[] Encode(ulong value)
    {
        for (var extra = 0; extra < 8; extra++)
        {
            if (value >> (8 * extra) < 1UL << (7 - extra))
            {
                var bytes = new byte[extra + 1];
                bytes[0] = (byte)((0xFF00 >> extra) & 0xFF | (int)(value >> (8 * extra)));
                for (var i = 0; i < extra; i++)
                    bytes[i + 1] = (byte)(value >> (8 * i));
                return bytes;
            }
        }

        var full = new byte[9];
        full[0] = 0xFF;
        for (var i = 0; i < 8; i++)
            full[i + 1] = (byte)(value >> (8 * i));
        return full;
    }
}
