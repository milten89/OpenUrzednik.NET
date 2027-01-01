using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Archive;
using OpenUrzednik.MF.WhiteList.FlatFile.Binary;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Archive;

// Library code awaits with ConfigureAwait(false): a decode started on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one of the decode's asynchronous calls late: a read of the archive before SharpCompress opens it (the start header,
// then the next header and the packed file list for the layout check) or a write of the day file. The test runs once for each call
// the first run counted, so every await on the way to each of them starts on the caller's context. SharpCompress's own reads are
// synchronous.
public sealed partial class ArchiveDecoderTest
{
    [Theory]
    [InlineData("valid.7z", false)]
    [InlineData("checksum-wrong.7z", false)]
    [InlineData("valid.7z", true)]
    [InlineData("checksum-wrong.7z", true)]
    public async Task DecodeAsync_InASynchronizationContext_NeverResumesOnIt(string fixture, bool pipelined)
    {
        // Arrange: the single stream or the pipelined decode (which waits for the producer with await, and whose consumer reads block
        // on the calling thread, never on the context).
        var archive = ArchiveFixtures.Bytes(fixture);
        var pipeline = pipelined ? SmallPipeline : null;
        var counted = await DecodeOnContextAsync(archive, new YieldSchedule(0), pipeline);
        counted.Directory.Dispose();
        var calls = counted.Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, _, directory) = await DecodeOnContextAsync(archive, new YieldSchedule(yieldAt), pipeline);
            using var scope = directory;

            // Assert
            posts.ShouldBe(0, Invariant($"call {yieldAt} of {calls}"));
            result.IsSuccess.ShouldBe(fixture == "valid.7z");
        }

        calls.ShouldBeGreaterThan(2);
    }

    private static async Task<(int Posts, OpenUrzednikResult<BinaryDayInfo> Result, YieldSchedule Schedule, TempDirectory Directory)> DecodeOnContextAsync(
        byte[] archive, YieldSchedule schedule, ArchivePipelineSettings? pipeline)
    {
        var directory = new TempDirectory();
        using var stream = new YieldingStream(new MemoryStream(archive), schedule);
        var settings = new DecoderSettings { WrapFile = file => new YieldingStream(file, schedule) };
        Task<OpenUrzednikResult<BinaryDayInfo>>? decode = null;
        var posts = await YieldSchedule.CountPostsAsync(
            () => decode = ArchiveDecoder.DecodeAsync(stream, directory.File("day.bin"), ArchiveFixtures.Day, settings, pipeline,
                TestContext.Current.CancellationToken), schedule);
        return (posts, await decode!, schedule, directory);
    }
}
