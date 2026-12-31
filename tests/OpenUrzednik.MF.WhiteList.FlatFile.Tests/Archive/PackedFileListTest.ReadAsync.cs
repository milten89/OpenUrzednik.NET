using System.IO.Hashing;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class PackedFileListTest
{
    [Fact]
    public async Task ReadAsync_SevenZipsPackedFileList_UnpacksIt()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");

        // Act
        var result = await ReadAsync(archive, PackedHeader(archive));

        // Assert
        result.Error.ShouldBeNull();
        var fileList = result.FileList.ShouldNotBeNull();
        fileList.Length.ShouldBe(ValidLength);
        Crc32.HashToUInt32(fileList).ShouldBe(ValidCrc);
        fileList.AsSpan(0, 6).ToArray().ShouldBe(new byte[] { 0x01, 0x04, 0x06, 0x00, 0x01, 0x09 });
    }

    [Fact]
    public async Task ReadAsync_RealDaysPackedFileList_UnpacksIt()
    {
        // Arrange: the headers of the ministry's archive of 14.12.2026 at their offsets, zeros instead of the data.
        using var archive = RealDayArchive.Open();
        var header = archive.PackedHeader();

        // Act
        var result = await PackedFileList.ReadAsync(archive, header, TestContext.Current.CancellationToken);

        // Assert
        result.Error.ShouldBeNull();
        var fileList = result.FileList.ShouldNotBeNull();
        fileList.Length.ShouldBe(RealDayArchive.FileListLength);
        Crc32.HashToUInt32(fileList).ShouldBe(RealDayArchive.FileListCrc);
        archive.Length.ShouldBe(249_743_096);
        SevenZipStartHeader.IsValid(archive.StartHeader, archive.Length).ShouldBeTrue();
        archive.StartHeader[7].ShouldBe((byte)4);
    }

    [Fact]
    public async Task ReadAsync_PackedWithLzmaData_UnpacksIt()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("lzma.7z");

        // Act
        var result = await ReadAsync(archive, PackedHeader(archive));

        // Assert
        result.Error.ShouldBeNull();
        result.FileList.ShouldNotBeNull().Length.ShouldBe(PackedHeader(archive).UnpackSize);
    }

    [Fact]
    public async Task ReadAsync_OtherCrc_ReturnsTheCrcError()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive) with { ExpectedCrc = ValidCrc ^ 1 };

        // Act
        var result = await ReadAsync(archive, header);

        // Assert
        result.Error.ShouldBe(PackedFileList.CrcMessage);
        result.FileList.ShouldBeNull();
    }

    [Theory]
    [InlineData(ValidLength - 1)]
    [InlineData(ValidLength + 1)]
    public async Task ReadAsync_OtherSizeThanPacked_ThrowsArchiveReadException(int unpackSize)
    {
        // Arrange: 7-Zip writes no end marker, so SharpCompress's LZMA decoder finds packed bytes left, or none where it needs more.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive) with { UnpackSize = unpackSize };

        // Act
        var exception = await Should.ThrowAsync<ArchiveReadException>(() => ReadAsync(archive, header));

        // Assert
        exception.InnerException.ShouldBeAssignableTo<SharpCompress.Common.SharpCompressException>();
    }

    [Fact]
    public async Task ReadAsync_EndMarkerBeforeTheDeclaredSize_ThrowsArchiveReadException()
    {
        // Arrange: an LZMA stream with an end marker after 100 bytes, declared as 101; SharpCompress 0.50.12 reports it.
        var (archive, header) = Packed(new byte[100], endMarker: true);

        // Act
        var exception = await Should.ThrowAsync<ArchiveReadException>(() => ReadAsync(archive, header with { UnpackSize = 101 }));

        // Assert
        exception.InnerException.ShouldBeAssignableTo<SharpCompress.Common.SharpCompressException>();
    }

    [Fact]
    public async Task ReadAsync_UnpackedShortOfTheDeclaredSize_ReturnsTheShortError()
    {
        // Arrange: an unpack that stops one byte short, as SharpCompress might if it returned the end of the stream instead of throwing.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        using var stream = new MemoryStream(archive);

        // Act
        var result = await PackedFileList.ReadAsync(stream, PackedHeader(archive),
            static (wrapper, length, fileList) => PackedFileList.Unpack(wrapper, length, fileList) - 1, TestContext.Current.CancellationToken);

        // Assert
        result.Error.ShouldBe(PackedFileList.ShortMessage);
        result.FileList.ShouldBeNull();
    }

    [Fact]
    public async Task ReadAsync_AnyUnpack_GetsTheWrapperAndAnEmptyFileList()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive);
        using var stream = new MemoryStream(archive);
        var calls = 0;

        // Act
        var result = await PackedFileList.ReadAsync(stream, header, (wrapper, length, fileList) =>
        {
            calls++;
            SevenZipStartHeader.IsValid(wrapper.AsSpan(0, SevenZipStartHeader.Length), length).ShouldBeTrue();
            wrapper.AsSpan(SevenZipStartHeader.Length, header.PackSize).ToArray()
                .ShouldBe(archive.AsSpan(SevenZipStartHeader.Length + (int)header.PackPosition, header.PackSize).ToArray());
            fileList.Length.ShouldBe(ValidLength);
            fileList.ShouldAllBe(static b => b == 0);
            return PackedFileList.Unpack(wrapper, length, fileList);
        }, TestContext.Current.CancellationToken);

        // Assert
        calls.ShouldBe(1);
        result.FileList.ShouldNotBeNull().Length.ShouldBe(ValidLength);
    }

    [Fact]
    public async Task ReadAsync_EndMarkerAtTheDeclaredSize_UnpacksIt()
    {
        // Arrange
        var data = Enumerable.Range(0, 300).Select(static i => (byte)i).ToArray();
        var (archive, header) = Packed(data, endMarker: true);

        // Act
        var result = await ReadAsync(archive, header);

        // Assert
        result.Error.ShouldBeNull();
        result.FileList.ShouldBe(data);
    }

    [Fact]
    public async Task ReadAsync_PackedBytesDamaged_ReturnsTheFileListAnErrorOrThrowsArchiveReadException()
    {
        // Arrange: every byte of the packed file list flipped in turn. LZMA ignores its first byte, so that one still unpacks.
        var valid = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(valid);
        var start = SevenZipStartHeader.Length + (int)header.PackPosition;

        for (var index = start; index < start + header.PackSize; index++)
        {
            var archive = (byte[])valid.Clone();
            archive[index] ^= 0xFF;

            // Act
            var result = await ReadOrCatchAsync(archive, header);

            // Assert
            result.ShouldBeOneOf(null, PackedFileList.ShortMessage, PackedFileList.CrcMessage, nameof(ArchiveReadException));
        }
    }

    [Fact]
    public async Task ReadAsync_StreamAtItsEnd_ReadsThePackedBytesWhereTheyAre()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        using var stream = new MemoryStream(archive);
        stream.Position = stream.Length;

        // Act
        var result = await PackedFileList.ReadAsync(stream, PackedHeader(archive), TestContext.Current.CancellationToken);

        // Assert
        result.FileList.ShouldNotBeNull().Length.ShouldBe(ValidLength);
    }

    [Fact]
    public async Task ReadAsync_Cancelled_Throws()
    {
        // Arrange
        var archive = ArchiveFixtures.Bytes("valid.7z");
        using var stream = new MemoryStream(archive);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => PackedFileList.ReadAsync(stream, PackedHeader(archive), source.Token));
    }

    // The error's message, or the name of ArchiveReadException when SharpCompress threw.
    public static TheoryData<string, int, int, uint> AcceptedEdges => new()
    {
        { "packed size 0", 0, ValidLength, 1 << 12 },
        { "unpacked size 0", 113, 0, 1 << 12 },
        { "both sizes 0", 0, 0, 1 << 12 },
        { "dictionary 0", 113, ValidLength, 0 },
        { "dictionary 1 MiB", 113, ValidLength, 1 << 20 },
    };

    [Theory]
    [MemberData(nameof(AcceptedEdges))]
    public async Task ReadAsync_EdgeTheCheckAccepts_ReturnsAResultOrThrowsArchiveReadException(string edge, int packSize, int unpackSize, uint dictionary)
    {
        // Arrange: valid.7z's packed file list with sizes and a dictionary SevenZipPackedHeader.Check lets through.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive) with { PackSize = packSize, UnpackSize = unpackSize, Dictionary = dictionary };

        // Act
        var read = Task.Run(() => ReadOrCatchAsync(archive, header), TestContext.Current.CancellationToken);
        // The real clock is the point: a hang guard, so a read that never ends (the largest dictionary and sizes the check accepts) fails the test instead of hanging it.
        var finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(30), TimeProvider.System, TestContext.Current.CancellationToken));

        // Assert
        finished.ShouldBe(read, edge);
        (await read).ShouldBeOneOf([null, PackedFileList.ShortMessage, PackedFileList.CrcMessage, nameof(ArchiveReadException)], edge);
    }

    private static async Task<string?> ReadOrCatchAsync(byte[] archive, SevenZipPackedHeader.PackedHeader header)
    {
        try
        {
            var result = await ReadAsync(archive, header);
            return result.Error;
        }
        catch (ArchiveReadException)
        {
            return nameof(ArchiveReadException);
        }
    }
}
