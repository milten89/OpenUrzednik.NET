using System.Text;

using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

public sealed partial class ArchiveDecoderTest
{
    [Theory]
    [InlineData(130)]                                   // the checksum and two spaces
    [InlineData(FlatFileLimits.MaxChecksumLength)]
    public void ReadChecksum_UpToTheLimit_ReadsTheChecksum(int length)
    {
        // Arrange
        using var entry = new MemoryStream(ChecksumEntry(length));
        var checksum = new byte[Sha512Sum.HashLength];

        // Act
        var error = ArchiveDecoder.ReadChecksum(entry, checksum);

        // Assert
        error.ShouldBeNull();
        FlatFileSamples.Hex(checksum).ShouldBe(ArchiveFixtures.JsonSha512);
        entry.Position.ShouldBe(length);
    }

    [Theory]
    [InlineData(FlatFileLimits.MaxChecksumLength + 1)]
    [InlineData(FlatFileLimits.MaxChecksumLength + 2)]
    [InlineData(1 << 20)]
    public void ReadChecksum_OverTheLimit_ReturnsTheLongErrorAfterReadingOneByteMore(int length)
    {
        // Arrange: an entry longer than its declared size, which the size check passed.
        using var entry = new MemoryStream(ChecksumEntry(length));

        // Act
        var error = ArchiveDecoder.ReadChecksum(entry, new byte[Sha512Sum.HashLength]);

        // Assert
        error.ShouldNotBeNull().Message.ShouldBe("The flat file's .sha512sum entry is longer than the limit.");
        entry.Position.ShouldBe(FlatFileLimits.MaxChecksumLength + 1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(127)]
    public void ReadChecksum_NoChecksum_ReturnsTheInvalidError(int length)
    {
        // Arrange
        using var entry = new MemoryStream(Encoding.ASCII.GetBytes(ArchiveFixtures.JsonSha512), 0, length);

        // Act
        var error = ArchiveDecoder.ReadChecksum(entry, new byte[Sha512Sum.HashLength]);

        // Assert
        error.ShouldNotBeNull().Message.ShouldBe("The flat file's .sha512sum entry holds no SHA-512 checksum.");
    }

    // The test day's checksum, two spaces and a name of x as long as it takes to make the entry the given length.
    private static byte[] ChecksumEntry(int length)
        => Encoding.ASCII.GetBytes(ArchiveFixtures.JsonSha512 + "  " + new string('x', length - ArchiveFixtures.JsonSha512.Length - 2));
}
