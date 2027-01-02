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

    // BinaryFileAsync's file, once it has decoded it.
    private static byte[]? CachedBinaryFile;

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

    // A client on `timeProvider`'s clock; `afterDecoding` runs on each working file an archive was decoded into, before its check.
    private WhiteListFlatFileDownloadClient ClientAt(TimeProvider timeProvider, Action<string>? afterDecoding = null, OpenUrzednikTelemetry? telemetry = null)
    {
        var handler = new DelegatingStubHttpMessageHandler((_, _) =>
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(Respond());
        });
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        return new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = _work.FullPath }, timeProvider, telemetry)
        {
            AfterDecoding = afterDecoding,
        };
    }

    // A refresher whose clock and client's clock are `days` after Now: 31 and more, the fixtures' day is more than 30 days back, which
    // the ministry no longer keeps (#553's last resort for a damaged archive); its downloads fail.
    private WhiteListFlatFileRefresher ExpiredSut(int days = 31, IWhiteListFlatFileStore? store = null, IWhiteListFlatFileArchiveStore? archiveStore = null,
        IWhiteListFlatFileArchiveFormat? archiveFormat = null, WhiteListFlatFileOptions? options = null, OpenUrzednikTelemetry? telemetry = null,
        WhiteListFlatFileDownloadClient? client = null)
    {
        var clock = ExpiredClock(days);
        return new WhiteListFlatFileRefresher(client ?? ClientAt(clock), store ?? _hot, archiveStore ?? _cold, archiveFormat, options: options, timeProvider: clock,
            telemetry: telemetry);
    }

    // ExpiredSut's refresher, 31 days on, with a ministry archive store (#628).
    private WhiteListFlatFileRefresher ExpiredSutWith(IWhiteListFlatFileArchiveStore ministryArchiveStore, IWhiteListFlatFileStore? store = null,
        WhiteListFlatFileOptions? options = null)
    {
        var clock = ExpiredClock(31);
        return new WhiteListFlatFileRefresher(ClientAt(clock), store ?? _hot, _cold, ministryArchiveStore: ministryArchiveStore, options: options,
            timeProvider: clock);
    }

    // A clock `days` after Now, with every download failing.
    private FakeTimeProvider ExpiredClock(int days)
    {
        Respond = static () => new HttpResponseMessage(HttpStatusCode.NotFound);
        return new FakeTimeProvider(Now.AddDays(days));
    }

    // A ministry archive store with the fixtures' original .7z of the day (#628).
    private static FakeArchiveStore MinistryStoreWithTheOriginal()
    {
        var ministry = new FakeArchiveStore();
        ministry.Add(Day, MinistryArchive());
        return ministry;
    }

    // The fixtures' binary day file with a byte of the header's XXH128 changed: the header and the table no longer match it.
    private static async Task<byte[]> HeaderDamagedBinaryFileAsync()
    {
        var bytes = await BinaryFileAsync();
        bytes[FlatFile.Binary.BinaryDayFormat.ChecksumOffset] ^= 0xFF;
        return bytes;
    }

    // The fixtures' binary day file with a byte of its masks changed: the block they lie in (block 128, with the end of the exempt
    // index) no longer matches its block hash, and the day can't be imported in part.
    private static async Task<byte[]> MasksDamagedBinaryFileAsync()
    {
        var bytes = await BinaryFileAsync();
        var masks = System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(FlatFile.Binary.BinaryDayFormat.MasksOffsetOffset));
        bytes[masks] ^= 0x01;
        return bytes;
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

    // The binary day file of the fixtures' day, as the default archive format keeps it: a copy the caller may change. The fixtures'
    // archive is decoded once per test run, since many tests start from the file and a mutation run repeats them for each mutant.
    private static async Task<byte[]> BinaryFileAsync()
    {
        var binaryFile = Volatile.Read(ref CachedBinaryFile);
        if (binaryFile is null)
        {
            using var directory = new TempDirectory();
            using var day = await StoreDays.MinistryAsync(directory);
            binaryFile = await File.ReadAllBytesAsync(day.CurrentPath, Token);
            Volatile.Write(ref CachedBinaryFile, binaryFile);
        }

        return (byte[])binaryFile.Clone();
    }

    private static void ShouldBeTheTestDay(OpenUrzednikResult<WhiteListFlatFileRefreshResult> result, WhiteListFlatFileRefreshSource source,
        bool replacedDamagedArchive = false, DateTime[]? deletedDays = null, long damagedBlockCount = 0)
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
        result.Value.DamagedBlockCount.ShouldBe(damagedBlockCount);
    }

    private async Task<bool> HotHasDayAsync() => (await _hot.GetDayAsync(Day, Token)).IsSuccess;

    private static TError ShouldFailWith<TError>(OpenUrzednikResult<WhiteListFlatFileRefreshResult> result)
        where TError : OpenUrzednikError
    {
        result.IsFailure.ShouldBeTrue();
        return result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<TError>()!;
    }

    // A hot store that has the day or not, lists the given days, and imports and deletes successfully; it can't replace a day.
    private static IWhiteListFlatFileStore HotStore(bool hasDay, params DateTime[] listed)
        => Configured(Substitute.For<IWhiteListFlatFileStore>(), hasDay, listed);

    // A hot store that has the day and replaces it in one swap (#554).
    private static IWhiteListFlatFileStore ReplaceableHotStore()
    {
        var store = Configured(Substitute.For<IWhiteListFlatFileStore, IWhiteListFlatFileReplaceableStore>(), hasDay: true, Day);
        ((IWhiteListFlatFileReplaceableStore)store).ReplaceAsync(Arg.Any<WhiteListFlatFileDay>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Success());
        return store;
    }

    private static IWhiteListFlatFileStore Configured(IWhiteListFlatFileStore store, bool hasDay, params DateTime[] listed)
    {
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
