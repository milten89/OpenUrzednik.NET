using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// Library code awaits with ConfigureAwait(false): a check started on a UI or ASP.NET (.NET Framework) context never resumes on it.
public sealed partial class PackedFileListTest
{
    [Fact]
    public async Task ReadAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the read of the packed bytes, the only asynchronous call, completes late, so its await starts on the caller's context.
        var archive = ArchiveFixtures.Bytes("valid.7z");
        var header = PackedHeader(archive);
        var schedule = new YieldSchedule(1);
        using var stream = new YieldingStream(new MemoryStream(archive), schedule);
        Task<PackedFileList.FileListResult>? read = null;

        // Act
        var posts = await CountingSynchronizationContext.CountPostsAsync(
            () => read = PackedFileList.ReadAsync(stream, header, TestContext.Current.CancellationToken));
        var result = await read!;

        // Assert
        posts.ShouldBe(0);
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        result.FileList.ShouldNotBeNull().Length.ShouldBe(ValidLength);
    }
}
