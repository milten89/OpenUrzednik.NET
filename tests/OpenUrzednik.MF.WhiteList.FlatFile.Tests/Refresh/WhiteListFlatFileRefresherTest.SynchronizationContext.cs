using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.Core;
using OpenUrzednik.MF.WhiteList.FlatFile.Json;
using OpenUrzednik.TestCommon;

using Shouldly;

using static System.FormattableString;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// Library code awaits with ConfigureAwait(false): a refresh started on a UI or ASP.NET (.NET Framework) context never resumes on it.
// Each run makes one call of the refresher to a store or the archive format late, and every call before it completes at once, so
// every await on the way to it starts on the caller's context; the schedule shows that it did. One more run makes the download
// client's first read or write late instead. The client's other calls complete at once and count on a schedule of their own: the
// client's own awaits have their tests (WhiteListFlatFileDownloadClientTest), and each of its calls here would decode the archive
// again for every mutant of the refresher.
public sealed partial class WhiteListFlatFileRefresherTest
{
    public static TheoryData<string> Paths => ["download", "binary", "restore", "redownload", "previous", "original", "healed", "repair", "repair-delete"];

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AnyMethod_InASynchronizationContext_NeverResumesOnIt(string path)
    {
        // Arrange
        var binary = await BinaryFileAsync();
        var damaged = await DamagedBinaryFileAsync();
        var counted = new YieldSchedule(0);
        await RefreshOnContextAsync(path, binary, damaged, counted, new YieldSchedule(0));
        var calls = counted.Calls;

        for (var yieldAt = 0; yieldAt <= calls; yieldAt++)
        {
            // Act: run 0 makes the client's first call late.
            var schedule = new YieldSchedule(yieldAt);
            var clientSchedule = new YieldSchedule(yieldAt == 0 ? 1 : 0);
            var (posts, result) = await RefreshOnContextAsync(path, binary, damaged, schedule, clientSchedule);

            // Assert
            var call = Invariant($"{path}: call {yieldAt} of {calls}");
            (yieldAt == 0 ? clientSchedule : schedule).ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>(call);
            posts.ShouldBe(0, call);
            result.IsSuccess.ShouldBeTrue(call);
        }

        calls.ShouldBeGreaterThan(5);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AnyMethod_ValidatorOnASecondThread_PostsNothingToTheContext(string path)
    {
        // Arrange
        var binary = await BinaryFileAsync();
        var damaged = await DamagedBinaryFileAsync();

        // Act: every call completes at once, and the download client checks its day file on a second thread.
        var (posts, result) = await RefreshOnContextAsync(path, binary, damaged, new YieldSchedule(0), new YieldSchedule(0), secondThread: true);

        // Assert
        posts.ShouldBe(0, path);
        result.IsSuccess.ShouldBeTrue(path);
    }

    // The download path saves the original and the cold cache's archive and trims all three stores; the binary path restores the day
    // from the cold cache's binary day file; the restore path restores it from the archive store's ministry archive; the redownload
    // path replaces an unknown archive with a download, and the previous path restores the previous archive of a damaged one instead;
    // the original path restores an unknown archive's day from the ministry archive store's original (#628), and the healed path a
    // damaged archive's after a failed download, replacing the damaged archive with the original's encoding. The two repair paths (#554)
    // download a day the hot store has, and replace it there in one swap or by a delete and an import.
    private async Task<(int Posts, OpenUrzednikResult<WhiteListFlatFileRefreshResult> Result)> RefreshOnContextAsync(string path, byte[] binary,
        byte[] damaged, YieldSchedule schedule, YieldSchedule clientSchedule, bool secondThread = false)
    {
        var cancellationToken = Token;
        using var served = new YieldingStream(new MemoryStream(MinistryArchive()), clientSchedule);
        var response = path == "healed"
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(served) };
        var httpClient = new HttpClient(new StubHttpMessageHandler(response));
        _httpClients.Add(httpClient);
        // The validator checks on one thread unless the test asks for a second: with a second thread, a read after the first wait for a check starts on the thread pool,
        // not on the caller's context, which the late-call test asserts (the second-thread case asserts only that nothing is posted).
        var options = new WhiteListFlatFileOptions { WorkDirectory = _work.FullPath, ValidatorSecondThread = secondThread };
        var client = new WhiteListFlatFileDownloadClient(httpClient, options, new FakeTimeProvider(Now))
        {
            WrapWorkFile = file => new YieldingStream(file, clientSchedule),
            DecoderSettings = new DecoderSettings { WrapFile = file => new YieldingStream(file, clientSchedule) },
        };

        var cold = new FakeArchiveStore { Schedule = schedule };
        var ministry = new FakeArchiveStore { Schedule = schedule };
        foreach (var older in new[] { D(18), D(19) })
        {
            cold.Add(older, binary);
            ministry.Add(older, MinistryArchive());
        }

        var format = ArrangeDay(path, cold, ministry, binary, damaged);
        var store = path switch
        {
            "repair" => new Late.ReplaceableStore(ReplaceableHotStore(), schedule),
            "repair-delete" => new Late.Store(HotStore(hasDay: true), schedule),
            _ => new Late.Store(HotStore(hasDay: false, D(17), D(18)), schedule),
        };
        var sut = new WhiteListFlatFileRefresher(client, store, cold, new Late.Format(format, schedule), new RecordingPolicy(static _ => [D(17)]),
            ministry, new WhiteListFlatFileOptions
            {
                MaxArchiveDays = 2,
                MaxMinistryArchiveDays = 2,
                DamagedArchive = path is "previous" or "original" ? WhiteListFlatFileDamagedArchive.KeepPrevious : WhiteListFlatFileDamagedArchive.Redownload,
            },
            new FakeTimeProvider(Now));

        Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>>? refresh = null;
        var posts = await YieldSchedule.CountPostsAsync(
            () => refresh = path switch
            {
                "restore" => sut.RestoreAsync(Day, cancellationToken),
                "repair" or "repair-delete" => sut.RepairAsync(Day, cancellationToken),
                _ => sut.RefreshAsync(Day, cancellationToken),
            },
            schedule, clientSchedule);
        return (posts, await refresh!);
    }

    // Puts the path's archives of the day into the stores; returns the cold cache's archive format.
    private static IWhiteListFlatFileArchiveFormat ArrangeDay(string path, FakeArchiveStore cold, FakeArchiveStore ministry, byte[] binary, byte[] damaged)
    {
        if (path == "binary")
        {
            cold.Add(Day, binary);
        }
        else if (path == "redownload")
        {
            // Unknown bytes fail in the archive format, before the client reads them: its first call is then the download's.
            cold.Add(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        }
        else if (path == "previous")
        {
            cold.Add(Day, damaged);
            cold.AddPrevious(Day, binary);
        }
        else if (path == "original")
        {
            // As in the redownload path, the client's first call is then the copy of the original.
            cold.Add(Day, [1, 2, 3, 4, 5, 6, 7, 8, 9]);
            ministry.Add(Day, MinistryArchive());
        }
        else if (path == "healed")
        {
            cold.Add(Day, damaged);
            ministry.Add(Day, MinistryArchive());
        }
        else if (path == "restore")
        {
            cold.Add(Day, MinistryArchive());
            return new WhiteListFlatFileMinistryArchiveFormat();
        }

        return new WhiteListFlatFileBinaryArchiveFormat();
    }

    [Theory]
    [InlineData("archive")]
    [InlineData("previous")]
    [InlineData("no-original")]
    [InlineData("damaged-original")]
    public async Task RestoreAsync_DamagedArchiveOfAnExpiredDayInASynchronizationContext_NeverResumesOnIt(string path)
    {
        // Arrange: #553's last resort, from the archive or the previous archive. Each run makes one call of the refresher (to the
        // archive store, the format or the memory store's read) late; run 0 makes the download client's last call late instead, one of
        // the last resort's open. The client's other calls complete at once: its own awaits have their tests, and a run per call would
        // open the archive again for every mutant of the refresher.
        var counted = new YieldSchedule(0);
        var clientCounted = new YieldSchedule(0);
        await ImportDamagedOnContextAsync(path, counted, clientCounted);

        for (var yieldAt = 0; yieldAt <= counted.Calls; yieldAt++)
        {
            // Act
            var schedule = new YieldSchedule(yieldAt);
            var clientSchedule = new YieldSchedule(yieldAt == 0 ? clientCounted.Calls : 0);
            var (posts, result) = await ImportDamagedOnContextAsync(path, schedule, clientSchedule);

            // Assert
            var call = Invariant($"{path}: call {yieldAt} of {counted.Calls}");
            (yieldAt == 0 ? clientSchedule : schedule).ContextAtYield.ShouldBeOfType<CountingSynchronizationContext>(call);
            posts.ShouldBe(0, call);
            result.Value.DamagedBlockCount.ShouldBe(1, call);
        }

        counted.Calls.ShouldBeGreaterThan(3);
    }

    // A restore of the fixtures' day 31 days later into a memory store: the archive is damaged in block 0 ("archive"), or in its header
    // with a previous archive damaged in block 0 ("previous"); with a ministry archive store that doesn't have the day ("no-original")
    // or whose original fails its check ("damaged-original", an empty file), the archive damaged in block 0 too (#628).
    private async Task<(int Posts, OpenUrzednikResult<WhiteListFlatFileRefreshResult> Result)> ImportDamagedOnContextAsync(string path,
        YieldSchedule schedule, YieldSchedule clientSchedule)
    {
        var clock = new FakeTimeProvider(Now.AddDays(31));
        var httpClient = new HttpClient(new StubHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.NotFound)));
        _httpClients.Add(httpClient);
        // The validator checks on one thread: a second one would leave the caller's context before the last resort starts.
        var options = new WhiteListFlatFileOptions { WorkDirectory = _work.FullPath, ValidatorSecondThread = false };
        var client = new WhiteListFlatFileDownloadClient(httpClient, options, clock)
        {
            WrapWorkFile = file => new YieldingStream(file, clientSchedule),
        };
        var cold = new FakeArchiveStore { Schedule = schedule };
        if (path == "previous")
        {
            cold.Add(Day, await HeaderDamagedBinaryFileAsync());
            cold.AddPrevious(Day, await DamagedBinaryFileAsync());
        }
        else
        {
            cold.Add(Day, await DamagedBinaryFileAsync());
        }

        var ministry = path is "no-original" or "damaged-original" ? new FakeArchiveStore { Schedule = schedule } : null;
        // An empty original fails in the decoder at once, so the client's last call (the last resort's open) still starts on the context.
        if (path == "damaged-original")
            ministry!.Add(Day, []);

        var hot = new WhiteListFlatFileMemoryStore();
        var read = hot.Read;
        hot.Read = async (day, cancellationToken) =>
        {
            await Late.Call(schedule, cancellationToken).ConfigureAwait(false);
            return await read(day, cancellationToken).ConfigureAwait(false);
        };
        var sut = new WhiteListFlatFileRefresher(client, hot, cold, new Late.Format(new WhiteListFlatFileBinaryArchiveFormat(), schedule),
            ministryArchiveStore: ministry, options: KeepPrevious, timeProvider: clock);

        Task<OpenUrzednikResult<WhiteListFlatFileRefreshResult>>? restore = null;
        var posts = await YieldSchedule.CountPostsAsync(() => restore = sut.RestoreAsync(Day, Token), schedule, clientSchedule);
        return (posts, await restore!);
    }
}
