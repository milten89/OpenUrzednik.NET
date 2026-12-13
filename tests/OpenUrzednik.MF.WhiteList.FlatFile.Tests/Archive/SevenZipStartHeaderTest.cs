using System.Buffers.Binary;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class SevenZipStartHeaderTest
{
    // valid.7z's start header: version 0.4, next header of 34 bytes right before the end of its 1,831 bytes.
    private static byte[] ValidHeader() => ArchiveFixtures.Bytes("valid.7z").AsSpan(0, SevenZipStartHeader.Length).ToArray();

    // A start header with the given next header offset and size, and a valid CRC.
    private static byte[] Header(ulong nextHeaderOffset, ulong nextHeaderSize)
    {
        var header = ValidHeader();
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(12), nextHeaderOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(20), nextHeaderSize);
        ArchiveFixtures.FixStartHeaderCrc(header);
        return header;
    }
}
