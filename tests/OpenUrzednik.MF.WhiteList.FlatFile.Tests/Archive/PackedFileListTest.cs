using System.Buffers.Binary;
using System.IO.Hashing;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using SharpCompress.Compressors.LZMA;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PackedFileListTest
{
    // valid.7z's unpacked file list: 158 bytes with this CRC-32.
    private const int ValidLength = 158;
    private const uint ValidCrc = 0x3B3BAC3D;

    // The packed header of an archive, as the decoder checks it.
    private static SevenZipPackedHeader.PackedHeader PackedHeader(byte[] archive)
    {
        var header = archive.AsSpan(0, SevenZipStartHeader.Length);
        var checkedHeader = SevenZipPackedHeader.Check(ArchiveFixtures.NextHeader(archive), SevenZipStartHeader.NextHeaderSize(header),
            SevenZipStartHeader.NextHeaderOffset(header));
        checkedHeader.Error.ShouldBeNull();
        checkedHeader.Refusal.ShouldBeNull();
        return checkedHeader;
    }

    // An archive of the data packed with LZMA (a 4 KiB dictionary, with or without an end marker) right after a start header of zeros,
    // and its packed header: what ReadAsync reads.
    private static (byte[] Archive, SevenZipPackedHeader.PackedHeader Header) Packed(byte[] data, bool endMarker)
    {
        using var packed = new MemoryStream();
        packed.Write(new byte[SevenZipStartHeader.Length], 0, SevenZipStartHeader.Length);
        byte[] properties;
        using (var lzma = LzmaStream.Create(new LzmaEncoderProperties(endMarker, 1 << 12), false, packed))
        {
            lzma.Write(data, 0, data.Length);
            properties = lzma.Properties;
        }

        var archive = packed.ToArray();
        var header = new SevenZipPackedHeader.PackedHeader
        {
            PackSize = archive.Length - SevenZipStartHeader.Length,
            UnpackSize = data.Length,
            LzmaProperty = properties[0],
            Dictionary = BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(1)),
            ExpectedCrc = Crc32.HashToUInt32(data),
        };
        return (archive, header);
    }

    private static async Task<PackedFileList.FileListResult> ReadAsync(byte[] archive, SevenZipPackedHeader.PackedHeader header)
    {
        using var stream = new MemoryStream(archive);
        return await PackedFileList.ReadAsync(stream, header, TestContext.Current.CancellationToken);
    }
}
