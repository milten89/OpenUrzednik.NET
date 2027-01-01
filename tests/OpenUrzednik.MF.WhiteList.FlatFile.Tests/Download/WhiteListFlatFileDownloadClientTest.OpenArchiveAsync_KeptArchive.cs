using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Common;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Fact]
    public async Task OpenArchiveAsync_KeptArchive_ValidArchive_HandsItsCopyOverFromItsStart()
    {
        // Arrange: the source isn't at its start, so the kept copy must be the work file's, rewound, not the source.
        var sut = CreateSut();
        using var source = new MemoryStream([1, 2, 3, .. ArchiveFixtures.Bytes("valid.7z")]) { Position = 3 };
        OpenUrzednikResult<WhiteListFlatFileDay> result;

        using (var kept = new KeptArchive())
        {
            // Act
            result = await sut.OpenArchiveAsync(Day, source, kept, TestContext.Current.CancellationToken);

            // Assert: the archive as read, from its start, in a work file of its own next to the day's file.
            var archive = kept.Archive.ShouldNotBeNull();
            archive.ShouldNotBeSameAs(source);
            archive.Position.ShouldBe(0);
            using var copy = new MemoryStream();
            await archive.CopyToAsync(copy, 81_920, TestContext.Current.CancellationToken);
            copy.ToArray().ShouldBe(ArchiveFixtures.Bytes("valid.7z"));
            _directory.Files().Length.ShouldBe(2);
        }

        // Assert: disposing the kept archive deletes its work file; the day's file stays.
        using var day = result.Value;
        ShouldBeTheTestDay(result);
        _directory.Files().ShouldHaveSingleItem().ShouldBe(day.CurrentPath);
    }

    [Fact]
    public async Task OpenArchiveAsync_KeptArchive_WrittenFileDamaged_KeepsNothingAndLeavesNoFile()
    {
        // Arrange: the archive is fine, but the day file decoded from it fails its check.
        var sut = CreateSut(new HttpResponseMessage(System.Net.HttpStatusCode.NotImplemented), Damage);
        using var source = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        using var kept = new KeptArchive();

        // Act
        var result = await sut.OpenArchiveAsync(Day, source, kept, TestContext.Current.CancellationToken);

        // Assert
        ShouldFailWith<WhiteListFlatFileBlockDamagedError>(result);
        kept.Archive.ShouldBeNull();
        _directory.Files().ShouldBeEmpty();
    }
}
