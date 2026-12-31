using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// The ministry's archive layout (#576): what is refused before SharpCompress reads it, and what the options that accept another layout
// (WhiteListFlatFileOptions.AcceptOtherArchiveLayouts, the otherLayout callback) let through.
public sealed partial class ArchiveDecoderTest
{
    // 7-Zip's archives of valid.7z's entries packed in other ways (Fixtures/generate_archives.py) that SharpCompress decodes, and the
    // rule each breaks.
    public static TheoryData<string, string> DecodableOtherLayouts => new()
    {
        { "ppmd.7z", SevenZipFileList.MethodMessage },
        { "bzip2.7z", SevenZipFileList.MethodMessage },
        { "deflate.7z", SevenZipFileList.MethodMessage },
        { "copy.7z", SevenZipFileList.LayoutMessage },        // a packed stream per entry
        { "bcj-lzma.7z", SevenZipFileList.LayoutMessage },    // two coders
        { "plain-header.7z", SevenZipPackedHeader.PlainMessage },
    };

    [Fact]
    public async Task DecodeAsync_OtherLayout_LzmaData_DecodesTheTestDayWithoutARefusal()
    {
        // Arrange: LZMA instead of LZMA2, in the ministry's layout otherwise.
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("lzma.7z"), directory, otherLayout: refusals.Add);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
        refusals.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_MinistryLayout_CallsNothing()
    {
        // Arrange
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("valid.7z"), directory, otherLayout: refusals.Add);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
        refusals.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(DecodableOtherLayouts))]
    [InlineData("aes.7z", SevenZipFileList.LayoutMessage)]   // AES and LZMA2: two coders
    public async Task DecodeAsync_OtherLayout_NotAccepted_ReturnsTheRefusal(string fixture, string refusal)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory);

        // Assert
        ShouldFailToRead(result, directory, refusal).Exception.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(DecodableOtherLayouts))]
    public async Task DecodeAsync_OtherLayout_Accepted_DecodesTheTestDayAndReportsTheRuleOnce(string fixture, string refusal)
    {
        // Arrange
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act: the single stream and the pipelined path, once each.
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory, otherLayout: refusals.Add);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
        refusals.ShouldBe([refusal, refusal]);
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_EncryptedDataAccepted_FailsAsPinned()
    {
        // Arrange: AES and LZMA2, accepted as another layout; the decoder has no password, so SharpCompress throws its own
        // CryptographicException (a SharpCompressException), which SharpCompressCalls returns as the archive's error.
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("aes.7z"), directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, UnreadableMessage).Exception.ShouldBeOfType<SharpCompress.Common.CryptographicException>();
        refusals.ShouldBe([SevenZipFileList.LayoutMessage, SevenZipFileList.LayoutMessage]);
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_EncryptedFileList_IsInvalidEvenWhenAccepted()
    {
        // Arrange: AES before LZMA in the packed header, two coders, which no packed header of 7-Zip's structure has.
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes("header-encrypted.7z"), directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, SevenZipPackedHeader.InvalidMessage);
        refusals.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public async Task DecodeAsync_OtherLayout_OlderMinorVersion_IsRefused(byte minor)
    {
        // Arrange
        using var directory = new TempDirectory();

        // Act
        var result = await DecodeAsync(WithMinorVersion(ArchiveFixtures.Bytes("valid.7z"), minor), directory);

        // Assert
        ShouldFailToRead(result, directory, SevenZipStartHeader.VersionMessage);
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_OlderMinorVersionAccepted_DecodesTheTestDay()
    {
        // Arrange
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(WithMinorVersion(ArchiveFixtures.Bytes("valid.7z"), 2), directory, pipelines: [], otherLayout: refusals.Add);

        // Assert
        await ShouldDecodeTheTestDayAsync(result, directory);
        refusals.ShouldBe([SevenZipStartHeader.VersionMessage]);
    }

    [Theory]
    [InlineData("plain-header.7z")]   // the packed header's rule
    [InlineData("ppmd.7z")]           // the file list's rule
    public async Task DecodeAsync_OtherLayout_OlderMinorVersionAndAnotherRule_ReportsTheVersion(string fixture)
    {
        // Arrange
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var refused = await DecodeAsync(WithMinorVersion(ArchiveFixtures.Bytes(fixture), 2), directory, pipelines: []);
        var accepted = await DecodeAsync(WithMinorVersion(ArchiveFixtures.Bytes(fixture), 2), directory, pipelines: [], otherLayout: refusals.Add);

        // Assert
        refused.Errors.ShouldHaveSingleItem().Message.ShouldBe(SevenZipStartHeader.VersionMessage);
        accepted.IsSuccess.ShouldBeTrue();
        refusals.ShouldBe([SevenZipStartHeader.VersionMessage]);
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_OlderMinorVersionAndDamage_IsTheDamageEvenWhenAccepted()
    {
        // Arrange: the packed file list's CRC changed; the checks after the version still run.
        var archive = WithMinorVersion(WithFileListCrc(ArchiveFixtures.Bytes("valid.7z"), 0x01), 2);
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, PackedFileList.CrcMessage);
        refusals.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_NextHeaderDamaged_IsAnErrorEvenWhenAccepted()
    {
        // Arrange: each byte of the packed header flipped, the start header's CRC of it left as it was.
        var valid = ArchiveFixtures.Bytes("valid.7z");
        for (var index = ArchiveFixtures.NextHeaderStart(valid); index < valid.Length; index++)
        {
            var archive = (byte[])valid.Clone();
            archive[index] ^= 0xFF;
            using var directory = new TempDirectory();
            var refusals = new List<string>();

            // Act
            var result = await DecodeAsync(archive, directory, pipelines: [], otherLayout: refusals.Add);

            // Assert
            ShouldFailToRead(result, directory, SevenZipStartHeader.NextHeaderCrcMessage);
            refusals.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_PackedFileListCrcMismatch_IsAnErrorEvenWhenAccepted()
    {
        // Arrange
        var archive = WithFileListCrc(ArchiveFixtures.Bytes("valid.7z"), 0x80);
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, PackedFileList.CrcMessage);
        refusals.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_PackedFileListOutsideTheArchive_IsAnErrorEvenWhenAccepted()
    {
        // Arrange: the packed stream one byte longer, into the next header.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        archive[ArchiveFixtures.NextHeaderStart(archive) + 6] = 0x72;
        ArchiveFixtures.FixCrcs(archive);
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: refusals.Add);

        // Assert
        ShouldFailToRead(result, directory, SevenZipPackedHeader.OutsideMessage);
        refusals.ShouldBeEmpty();
    }

    [Fact]
    public async Task DecodeAsync_OtherLayout_DamagedPackedFileList_ReturnsSharpCompressExceptionEvenWhenAccepted()
    {
        // Arrange: a byte of the packed file list changed, so SharpCompress's LZMA decoder fails on it.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        archive[SevenZipStartHeader.Length + (int)SevenZipPackedHeaderTest.ValidPackPosition + 20] ^= 0xFF;
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(archive, directory, otherLayout: refusals.Add);

        // Assert
        result.IsFailure.ShouldBeTrue();
        directory.Files().ShouldBeEmpty();
        var error = result.Errors.ShouldHaveSingleItem().ShouldBeOfType<Core.Errors.SerializationError>();
        error.Message.ShouldBeOneOf(UnreadableMessage, PackedFileList.CrcMessage);
        refusals.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("checksum-wrong.7z", typeof(WhiteListFlatFileChecksumMismatchError))]
    [InlineData("checksum-1025.7z", typeof(WhiteListFlatFileChecksumInvalidError))]
    [InlineData("unsorted.7z", typeof(WhiteListFlatFileNotSortedError))]
    public async Task DecodeAsync_OtherLayout_OtherChecksAccepted_StillFail(string fixture, Type error)
    {
        // Arrange
        using var directory = new TempDirectory();
        var refusals = new List<string>();

        // Act
        var result = await DecodeAsync(ArchiveFixtures.Bytes(fixture), directory, otherLayout: refusals.Add);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType(error);
        directory.Files().ShouldBeEmpty();
        refusals.ShouldBeEmpty();
    }

    // The archive with the given minor version (byte 7, which the start header's CRC doesn't cover).
    private static byte[] WithMinorVersion(byte[] archive, byte minor)
    {
        archive[7] = minor;
        return archive;
    }

    // valid.7z with a bit of the packed file list's CRC in its next header flipped, and the next header's CRCs to match.
    private static byte[] WithFileListCrc(byte[] archive, byte flip)
    {
        archive[ArchiveFixtures.NextHeaderStart(archive) + 28] ^= flip;
        ArchiveFixtures.FixCrcs(archive);
        return archive;
    }
}
