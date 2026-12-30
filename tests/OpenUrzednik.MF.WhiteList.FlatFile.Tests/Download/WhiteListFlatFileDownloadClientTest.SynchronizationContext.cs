using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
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
        // Arrange: the decoder writes the day file through the thread pool, so the check of the written file never starts on the
        // caller's context. The context is set where the check starts (the async methods give the thread its own context back when
        // their step ends), and every read of the check is late, so each await of the check would resume on it.
        var context = new CountingSynchronizationContext();
        var sut = CreateSut(new HttpResponseMessage(HttpStatusCode.NotImplemented), _ => SynchronizationContext.SetSynchronizationContext(context),
            file => new YieldingStream(file));
        using var archive = new MemoryStream(ArchiveFixtures.Bytes("valid.7z"));

        // Act
        var result = await sut.OpenArchiveAsync(Day, archive, TestContext.Current.CancellationToken);

        // Assert
        context.Posts.ShouldBe(0);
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
        var posts = await CountingSynchronizationContext.CountPostsAsync(() => call = method switch
        {
            nameof(WhiteListFlatFileDownloadClient.DownloadAsync) => sut.DownloadAsync(Day, cancellationToken),
            nameof(WhiteListFlatFileDownloadClient.OpenArchiveAsync) => sut.OpenArchiveAsync(Day, archive, cancellationToken),
            nameof(WhiteListFlatFileDownloadClient.OpenDamagedBinaryAsync) => sut.OpenDamagedBinaryAsync(Day, file, cancellationToken),
            _ => sut.OpenBinaryAsync(Day, file, cancellationToken),
        });
        return (posts, await call!, schedule);
    }
}
