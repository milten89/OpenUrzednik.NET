using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task DownloadAsync_KeptArchive_ValidArchive_HandsTheArchiveOverFromItsStart()
    {
        // Arrange
        var sut = CreateSut(Archive("valid.7z"), out _);
        OpenUrzednikResult<WhiteListFlatFileDay> result;

        using (var kept = new KeptArchive())
        {
            // Act
            result = await sut.DownloadAsync(Day, kept, TestContext.Current.CancellationToken);

            // Assert: the archive as downloaded, from its start, in a work file of its own next to the day's file.
            var archive = kept.Archive.ShouldNotBeNull();
            archive.Position.ShouldBe(0);
            using var copy = new MemoryStream();
            await archive.CopyToAsync(copy, 81_920, TestContext.Current.CancellationToken);
            copy.ToArray().ShouldBe(ArchiveFixtures.Bytes("valid.7z"));
            _directory.Files().Length.ShouldBe(2);
        }

        // Assert: disposing the kept archive deletes its work file; the day's file stays.
        using var day = result.Value;
        _directory.Files().ShouldHaveSingleItem().ShouldBe(day.CurrentPath);
    }

    [Fact]
    public async Task DownloadAsync_KeptArchive_WrittenFileDamaged_KeepsNothingAndLeavesNoFile()
    {
        // Arrange: the archive is fine, but the day file decoded from it fails its check.
        var sut = CreateSut(Archive("valid.7z"), Damage);
        using var kept = new KeptArchive();

        // Act
        var result = await sut.DownloadAsync(Day, kept, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileChecksumMismatchError>(result);
        kept.Archive.ShouldBeNull();
    }
}
