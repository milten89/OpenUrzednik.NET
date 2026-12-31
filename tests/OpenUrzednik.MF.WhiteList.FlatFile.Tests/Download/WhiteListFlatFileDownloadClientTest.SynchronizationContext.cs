using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Download;

// Library code awaits with ConfigureAwait(false): a call started on a UI or ASP.NET (.NET Framework) context never resumes on it. Each
// run makes one asynchronous call late (a read of the body or the source, a write or read of a work file), so every await on the way
// to it starts on the caller's context.
public sealed partial class WhiteListFlatFileDownloadClientTest
{
    [Theory]
    [MemberData(nameof(Methods))]
    public async Task AnyMethod_InASynchronizationContext_NeverResumesOnIt(string method, string spanName)
    {
        // Arrange
        var binary = await BinaryFileAsync();
        var calls = (await CallOnContextAsync(method, binary, new YieldSchedule(0))).Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, _) = await CallOnContextAsync(method, binary, new YieldSchedule(yieldAt));

            // Assert
            posts.ShouldBe(0, Invariant($"{spanName}: call {yieldAt} of {calls}"));
            result.IsSuccess.ShouldBeTrue();
            result.Value.Dispose();
        }

        calls.ShouldBeGreaterThan(2);
    }

    [Fact]
    public async Task OpenDamagedBinaryAsync_InASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: a file with a damaged list block, which only this open accepts (#553).
        var binary = await BinaryFileAsync();
        binary[FlatFile.Binary.BinaryDayFormat.ActiveListOffset] ^= 0x01;
        const string method = nameof(WhiteListFlatFileDownloadClient.OpenDamagedBinaryAsync);
        var calls = (await CallOnContextAsync(method, binary, new YieldSchedule(0))).Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, _) = await CallOnContextAsync(method, binary, new YieldSchedule(yieldAt));

            // Assert
            posts.ShouldBe(0, Invariant($"call {yieldAt} of {calls}"));
            result.Value.DamagedBlocks.ShouldBe([0L]);
            result.Value.Dispose();
        }

        calls.ShouldBeGreaterThan(2);
    }

    [Fact]
    public async Task OpenArchiveAsync_CheckOfTheWrittenFileInASynchronizationContext_NeverResumesOnIt()
    {
        // Arrange: the decoder's real writes to the day file complete on the thread pool, so the check of the written file would never
        // start on the caller's context. Here the copy of the archive and the decode complete at once (the single stream, every call
        // of the archive's work file and the day file's writes through wrappers with no late call), so the check starts on the context;
        // its first read of the day file, the second work file the client opens, is late, so each await of the check on the way to it
        // would resume on the context.
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotImplemented)));
        _httpClients.Add(httpClient);
        var schedule = new YieldSchedule(1);
        var workFiles = 0;
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            Pipeline = null,
            DecoderSettings = new DecoderSettings { WrapFile = file => new YieldingStream(file, new YieldSchedule(0)) },
            WrapWorkFile = file => new YieldingStream(file, ++workFiles == 2 ? schedule : new YieldSchedule(0)),
        };
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));
        Task<OpenUrzednikResult<WhiteListFlatFileDay>>? open = null;

        // Act
        var posts = await YieldSchedule.CountPostsAsync(() => open = sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken), schedule);

        // Assert: the check's first read started on the context, so the test covers the check's awaits.
        workFiles.ShouldBe(2);
        schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>();
        posts.ShouldBe(0);
        var result = await open!;
        result.IsSuccess.ShouldBeTrue();
        result.Value.Dispose();
    }

    private async Task<(int Posts, OpenUrzednikResult<WhiteListFlatFileDay> Result, YieldSchedule Schedule)> CallOnContextAsync(string method,
        byte[] binary, YieldSchedule schedule)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var served = new YieldingStream(new MemoryStream(ArchiveFixtures.Bytes("valid.7z")), schedule);
        var body = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(served),
        };
        var httpClient = new HttpClient(new StubHttpMessageHandler(body));
        _httpClients.Add(httpClient);
        var sut = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _directory.FullPath }, new FakeTimeProvider(Now))
        {
            WrapWorkFile = file => new YieldingStream(file, schedule),
        };
        using var archive = new YieldingStream(new MemoryStream(ArchiveFixtures.Bytes("valid.7z")), schedule);
        using var file = new YieldingStream(new MemoryStream(binary), schedule);

        Task<OpenUrzednikResult<WhiteListFlatFileDay>>? call = null;
        var posts = await YieldSchedule.CountPostsAsync(() => call = method switch
        {
            nameof(WhiteListFlatFileDownloadClient.DownloadAsync) => sut.DownloadAsync(Day, cancellationToken),
            nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync) => sut.OpenArchiveAsync(Day, archive, cancellationToken),
            nameof(WhiteListFlatFileDownloadClient.OpenDamagedBinaryAsync) => sut.OpenDamagedBinaryAsync(Day, file, cancellationToken),
            _ => sut.OpenBinaryAsync(Day, file, cancellationToken),
        }, schedule);
        return (posts, await call!, schedule);
    }
}
