using System.Buffers.Binary;
using System.IO.Hashing;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PackedFileListTest
{
    [Fact]
    public void Wrap_SevenZipsPackedHeader_WritesA7zArchiveOfOneLzmaEntry()
    {
        // Arrange: the packed bytes after the start header, as ReadAsync reads them.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive);
        var wrapper = new byte[SevenZipStartHeader.Length + header.PackSize + 64];
        archive.AsSpan(SevenZipStartHeader.Length + (int)header.PackPosition, header.PackSize).CopyTo(wrapper.AsSpan(SevenZipStartHeader.Length));

        // Act
        var length = PackedFileList.Wrap(wrapper, header);

        // Assert: the start header of version 0.4 with both CRCs, then the packed bytes, then the plain header.
        byte[] plain =
        [
            0x01, 0x04, 0x06, 0x00, 0x01, 0x09, 0x71, 0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, 0x23, 0x03, 0x01, 0x01, 0x05, 0x5D, 0x00, 0x10, 0x00, 0x00,
            0x0C, 0x80, 0x9E, 0x00, 0x08, 0x00, 0x00, 0x05, 0x01, 0x11, 0x05, 0x00, 0x68, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];
        length.ShouldBe(SevenZipStartHeader.Length + header.PackSize + plain.Length);
        var start = wrapper.AsSpan(0, SevenZipStartHeader.Length).ToArray();
        SevenZipStartHeader.IsValid(start, length).ShouldBeTrue();
        start[7].ShouldBe((byte)4);
        SevenZipStartHeader.NextHeaderOffset(start).ShouldBe((ulong)header.PackSize);
        SevenZipStartHeader.NextHeaderSize(start).ShouldBe(plain.Length);
        BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(28)).ShouldBe(Crc32.HashToUInt32(plain));
        wrapper.AsSpan(SevenZipStartHeader.Length + header.PackSize, plain.Length).ToArray().ShouldBe(plain);
    }

    [Fact]
    public void Wrap_LargestSizesAndDictionary_WritesThemInTheHeader()
    {
        // Arrange: 1 MiB packed and unpacked (three bytes each), a 1 MiB dictionary and another property byte.
        var header = new SevenZipPackedHeader.PackedHeader
        {
            PackSize = (int)SevenZipPackedHeader.MaxPackSize,
            UnpackSize = (int)SevenZipPackedHeader.MaxUnpackSize,
            LzmaProperty = 0xE0,
            Dictionary = SevenZipPackedHeader.MaxDictionary,
        };
        var wrapper = new byte[SevenZipStartHeader.Length + header.PackSize + 64];

        // Act
        var length = PackedFileList.Wrap(wrapper, header);

        // Assert
        byte[] plain =
        [
            0x01, 0x04, 0x06, 0x00, 0x01, 0x09, 0xD0, 0x00, 0x00, 0x00, 0x07, 0x0B, 0x01, 0x00, 0x01, 0x23, 0x03, 0x01, 0x01, 0x05, 0xE0, 0x00, 0x00,
            0x10, 0x00, 0x0C, 0xD0, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x05, 0x01, 0x11, 0x05, 0x00, 0x68, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];
        length.ShouldBe(SevenZipStartHeader.Length + header.PackSize + plain.Length);
        wrapper.AsSpan(SevenZipStartHeader.Length + header.PackSize, plain.Length).ToArray().ShouldBe(plain);
        SevenZipStartHeader.IsValid(wrapper.AsSpan(0, SevenZipStartHeader.Length), length).ShouldBeTrue();
    }
}
