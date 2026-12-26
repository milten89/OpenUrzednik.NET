using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// Library code awaits with ConfigureAwait(false): a refresh started on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one asynchronous call late (a call to a store or the archive format, a read of the response or a stored archive, a
// write or read of a work file or the decoded day file), and every call before it completes at once, so every await on the way to it starts on the caller's
// context; the schedule shows that it did.
public sealed partial class WhiteListFlatFileRefresherTest
{
    public static TheoryData<string> Paths => ["download", "binary", "ministry", "restore"];

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AnyMethod_InASynchronizationContext_NeverResumesOnIt(string path)
    {
        // Arrange
        var binary = await BinaryFileAsync();
        var calls = (await RefreshOnContextAsync(path, binary, new YieldSchedule(0))).Schedule.Calls;

        for (var yieldAt = 1; yieldAt <= calls; yieldAt++)
        {
            // Act
            var (posts, result, schedule) = await RefreshOnContextAsync(path, binary, new YieldSchedule(yieldAt));

            // Assert
            var call = Invariant($"{path}: call {yieldAt} of {calls}");
            schedule.ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>(call);
            posts.ShouldBe(0, call);
            result.IsSuccess.ShouldBeTrue(call);
        }

        calls.ShouldBeGreaterThan(5);
    }

    // The download path saves the original and the cold cache's archive and trims all three stores; the binary and ministry paths
    // restore the day from the cold cache in that format; the restore path restores it from the archive store.
    private async Task<(int Posts, OpenUrzednikResult<WhiteListFlatFileDayInfo> Result, YieldSchedule Schedule)> RefreshOnContextAsync(string path,
        byte[] binary, YieldSchedule schedule)
    {
        var cancellationToken = Token;
        using var served = new YieldingStream(new MemoryStream(MinistryArchive()), schedule);
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(served) }));
        _httpClients.Add(httpClient);
        var client = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _work.FullPath }, new FakeTimeProvider(Now))
        {
            WrapWorkFile = file => new YieldingStream(file, schedule),
            DecoderSettings = new DecoderSettings { WrapFile = file => new YieldingStream(file, schedule) },
        };

        var cold = new FakeArchiveStore { Schedule = schedule };
        var ministry = new FakeArchiveStore { Schedule = schedule };
        foreach (var older in new[] { D(18), D(19) })
        {
            cold.Add(older, binary);
            ministry.Add(older, MinistryArchive());
        }

        IWhiteListFlatFileArchiveFormat format = new WhiteListFlatFileBinaryArchiveFormat();
        if (path == "binary")
            cold.Add(Day, binary);
        else if (path is "ministry" or "restore")
        {
            format = new WhiteListFlatFileMinistryArchiveFormat();
            cold.Add(Day, MinistryArchive());
        }

        var store = new Late.Store(HotStore(hasDay: false, D(17), D(18)), schedule);
        var sut = new WhiteListFlatFileRefresher(client, store, cold, new Late.Format(format, schedule), new RecordingPolicy(static _ => [D(17)]),
            ministry, new WhiteListFlatFileOptions { ColdCacheMaxFiles = 2, MinistryArchiveMaxFiles = 2 }, new FakeTimeProvider(Now));

        Task<OpenUrzednikResult<WhiteListFlatFileDayInfo>>? refresh = null;
        var posts = await CountingSynchronizationContext.CountPostsAsync(
            () => refresh = path == "restore" ? sut.RestoreAsync(Day, cancellationToken) : sut.RefreshAsync(Day, cancellationToken));
        return (posts, await refresh!, schedule);
    }
}
