using System.Net;

using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// Shared helpers; the tests are in one file per area. The download client answers every request with the fixtures' archive (or what
// a test sets), the hot store is a memory store unless a test needs to fail it, and the archive stores are FakeArchiveStores, which
// list newest first and return streams that can't seek.
public sealed partial class WhiteListFlatFileRefresherTest : IDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixtures' day.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly TempDirectory _work = new();
    private readonly List<HttpClient> _httpClients = [];
    private readonly WhiteListFlatFileMemoryStore _hot = new();
    private readonly FakeArchiveStore _cold = new();
    private int _requests;

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _work.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>What the next request returns; the fixtures' archive by default.</summary>
    private Func<HttpResponseMessage> Respond { get; set; } = static () => new(HttpStatusCode.OK) { Content = new ByteArrayContent(ArchiveFixtures.Bytes("valid.7z")) };

    private WhiteListFlatFileDownloadClient Client() => ClientAt(new FakeTimeProvider(Now));

    private WhiteListFlatFileDownloadClient ClientAt(TimeProvider timeProvider)
    {
        var handler = new DelegatingStubHttpMessageHandler((_, _) =>
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(Respond());
        });
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _work.FullPath }, timeProvider);
    }

    private WhiteListFlatFileRefresher CreateSut(IWhiteListFlatFileStore? store = null, IWhiteListFlatFileArchiveFormat? archiveFormat = null,
        IWhiteListFlatFileRetentionPolicy? retentionPolicy = null, IWhiteListFlatFileArchiveStore? ministryArchiveStore = null,
        WhiteListFlatFileOptions? options = null, OpenUrzednikTelemetry? telemetry = null, bool withoutArchiveStore = false)
        => new(Client(), store ?? _hot, withoutArchiveStore ? null : _cold, archiveFormat, retentionPolicy, ministryArchiveStore, options,
            new FakeTimeProvider(Now), telemetry);

    private static byte[] MinistryArchive() => ArchiveFixtures.Bytes("valid.7z");

    private static WhiteListFlatFileOptions KeepPrevious => new() { DamagedArchive = WhiteListFlatFileDamagedArchive.KeepPrevious };

    // The fixtures' binary day file with a byte of its first list changed: that block no longer matches its block hash.
    private static async Task<byte[]> DamagedBinaryFileAsync()
    {
        var bytes = await BinaryFileAsync();
        bytes[FlatFile.Binary.BinaryDayFormat.HeaderLength] ^= 0xFF;
        return bytes;
    }

    // The binary day file of the fixtures' day, as the default archive format keeps it.
    private static async Task<byte[]> BinaryFileAsync()
    {
        using var directory = new TempDirectory();
        using var day = await StoreDays.MinistryAsync(directory);
        return await File.ReadAllBytesAsync(day.CurrentPath, Token);
    }

    private static void ShouldBeTheTestDay(OpenUrzednikResult<WhiteListFlatFileRefreshResult> result, WhiteListFlatFileRefreshSource source,
        bool replacedDamagedArchive = false, DateTime[]? deletedDays = null)
    {
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.Message)));
        var day = result.Value.Day;
        day.Date.ShouldBe(Day);
        day.TransformationCount.ShouldBe(5000);
        day.Masks.ShouldBe([ArchiveFixtures.Mask]);
        day.ActiveCount.ShouldBe(ArchiveFixtures.ActiveCount);
        day.ExemptCount.ShouldBe(ArchiveFixtures.ExemptCount);
        result.Value.Source.ShouldBe(source);
        result.Value.ReplacedDamagedArchive.ShouldBe(replacedDamagedArchive);
        result.Value.DeletedDays.ShouldBe(deletedDays ?? []);
    }

    private async Task<bool> HotHasDayAsync() => (await _hot.GetDayAsync(Day, Token)).IsSuccess;

    private static TError ShouldFailWith<TError>(OpenUrzednikResult<WhiteListFlatFileRefreshResult> result)
        where TError : OpenUrzednikError
    {
        result.IsFailure.ShouldBeTrue();
        return result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<TError>()!;
    }

    // A hot store that has the day or not, lists the given days, and imports and deletes successfully.
    private static IWhiteListFlatFileStore HotStore(bool hasDay, params DateTime[] listed)
    {
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(hasDay
            ? OpenUrzednikResult.Success(new WhiteListFlatFileDayInfo(Day, 5000, [], 1, 2))
            : OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(new NotFoundError("No day.")));
        store.ImportAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success());
        store.ListDaysAsync(Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success<IReadOnlyList<DateTime>>(listed));
        store.DeleteDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Success());
        return store;
    }

    private static List<DateTime> DeletedDays(IWhiteListFlatFileStore store)
        => store.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IWhiteListFlatFileStore.DeleteDayAsync))
            .Select(call => (DateTime)call.GetArguments()[0]!)
            .ToList();

    private static DateTime D(int day, int hour = 0) => new(2019, 11, day, hour, 0, 0);

    /// <summary>A policy that records each context and returns what <c>select</c> gives.</summary>
    private sealed class RecordingPolicy(Func<WhiteListFlatFileRetentionContext, IReadOnlyList<DateTime>?> select) : IWhiteListFlatFileRetentionPolicy
    {
        public RecordingPolicy()
            : this(static _ => [])
        {
        }

        public List<WhiteListFlatFileRetentionContext> Contexts { get; } = [];

        public IReadOnlyList<DateTime> SelectDaysToDelete(WhiteListFlatFileRetentionContext context)
        {
            Contexts.Add(context);
            return select(context)!;
        }
    }
}
