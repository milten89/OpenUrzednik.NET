using OpenUrzednik.MF.WhiteList.FlatFile.Archive;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ArchiveDecoderTest
{
    [Fact]
    public async Task CheckLayoutAsync_MinistrysArchive_FindsNothing()
    {
        // Arrange: the headers of the ministry's archive of 14.12.2026 (Fixtures/PROVENANCE.md).
        using var archive = RealDayArchive.Open();

        // Act
        var layout = await ArchiveDecoder.CheckLayoutAsync(archive, archive.StartHeader, TestContext.Current.CancellationToken);

        // Assert
        layout.Error.ShouldBeNull();
        layout.Refusal.ShouldBeNull();
    }

    [Theory]
    [InlineData("valid.7z")]
    [InlineData("lzma.7z")]
    public async Task CheckLayoutAsync_7ZipArchiveOfTheMinistrysLayout_FindsNothing(string fixture)
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes(fixture);
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBeNull();
        layout.Refusal.ShouldBeNull();
    }

    [Theory]
    [InlineData("plain-header.7z", SevenZipPackedHeader.PlainMessage)]
    [InlineData("ppmd.7z", SevenZipFileList.MethodMessage)]
    public async Task CheckLayoutAsync_OtherLayout_FindsItsRule(string fixture, string refusal)
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes(fixture);
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBeNull();
        layout.Refusal.ShouldBe(refusal);
    }

    [Theory]
    [InlineData("valid.7z", null)]
    [InlineData("plain-header.7z", SevenZipPackedHeader.PlainMessage)]
    [InlineData("ppmd.7z", SevenZipFileList.MethodMessage)]
    public async Task CheckLayoutAsync_OlderMinorVersion_FindsTheVersionFirst(string fixture, string? laterRule)
    {
        // Arrange
        _ = laterRule;
        var bytes = ArchiveFixtures.Bytes(fixture);
        bytes[7] = 2;
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBeNull();
        layout.Refusal.ShouldBe(SevenZipStartHeader.VersionMessage);
    }

    [Fact]
    public async Task CheckLayoutAsync_OlderMinorVersionAndInvalidHeader_FindsTheErrorAndTheVersion()
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes("header-encrypted.7z");
        bytes[7] = 2;
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBe(SevenZipPackedHeader.InvalidMessage);
        layout.Refusal.ShouldBe(SevenZipStartHeader.VersionMessage);
    }

    [Fact]
    public async Task CheckLayoutAsync_OlderMinorVersionAndCrcMismatch_FindsOnlyTheError()
    {
        // Arrange
        var bytes = WithFileListCrc(ArchiveFixtures.Bytes("valid.7z"), 0x01);
        bytes[7] = 2;
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBe(PackedFileList.CrcMessage);
        layout.Refusal.ShouldBeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(SevenZipPackedHeader.PrefixLength)]
    [InlineData(SevenZipPackedHeader.PrefixLength + 1)]
    [InlineData(4096)]
    public async Task CheckLayoutAsync_PlainNextHeader_ReadsItWholeAndRefusesIt(int size)
    {
        // Arrange: a plain next header (its first byte is kHeader) of the given size, with its CRC, refused by that byte.
        var nextHeader = new byte[size];
        nextHeader[0] = 0x01;
        var bytes = ArchiveFixtures.WithNextHeader(ArchiveFixtures.Bytes("plain-header.7z"), nextHeader);
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBeNull();
        layout.Refusal.ShouldBe(SevenZipPackedHeader.PlainMessage);
        archive.Position.ShouldBe(ArchiveFixtures.NextHeaderStart(bytes) + size);
    }

    [Fact]
    public async Task CheckLayoutAsync_NextHeaderByteChanged_IsDamage()
    {
        // Arrange: every byte of valid.7z's next header flipped in turn, its CRC left as it was.
        var valid = ArchiveFixtures.Bytes("valid.7z");
        var start = ArchiveFixtures.NextHeaderStart(valid);

        for (var index = start; index < valid.Length; index++)
        {
            var bytes = (byte[])valid.Clone();
            bytes[index] ^= 0xFF;
            using var archive = new MemoryStream(bytes);

            // Act
            var layout = await CheckLayoutAsync(archive, bytes);

            // Assert
            layout.Error.ShouldBe(SevenZipStartHeader.NextHeaderCrcMessage, FormattableString.Invariant($"byte {index}"));
            layout.Refusal.ShouldBeNull();
        }
    }

    [Fact]
    public async Task CheckLayoutAsync_OlderMinorVersionAndNextHeaderCrcMismatch_FindsOnlyTheError()
    {
        // Arrange
        var bytes = ArchiveFixtures.Bytes("plain-header.7z");
        bytes[7] = 2;
        bytes[ArchiveFixtures.NextHeaderStart(bytes)] ^= 0x01;
        using var archive = new MemoryStream(bytes);

        // Act
        var layout = await CheckLayoutAsync(archive, bytes);

        // Assert
        layout.Error.ShouldBe(SevenZipStartHeader.NextHeaderCrcMessage);
        layout.Refusal.ShouldBeNull();
    }

    private static Task<ArchiveDecoder.LayoutCheck> CheckLayoutAsync(Stream archive, byte[] bytes)
        => ArchiveDecoder.CheckLayoutAsync(archive, bytes.AsSpan(0, SevenZipStartHeader.Length).ToArray(), TestContext.Current.CancellationToken);
}
