using System.Net;

using Microsoft.Extensions.Time.Testing;

using OpenUrzednik.MF.WhiteList.FlatFile.Formats;
using OpenUrzednik.MF.WhiteList.FlatFile.Tests.ColdCache;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Refresh;

// The refresher on the built-in disk stores in real temporary directories, for both built-in archive formats: the binary format's
// day file is read while the hot store takes the same file over by a rename (Windows allows that only to a reader that shares
// delete), and the stores and the work directory keep no file of their own after a refresh, a restore or a failed save.
public sealed class WhiteListFlatFileRefresherDiskTest : IDisposable
{
    // 12:00 on 2019-11-21 in Warsaw (CET): "today" is the fixtures' day.
    private static readonly DateTimeOffset Now = new(2019, 11, 21, 11, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Day = new(2019, 11, 21);

    private readonly TempDirectory _root = new();
    private readonly List<HttpClient> _httpClients = [];
    private int _requests;

    public void Dispose()
    {
        foreach (var httpClient in _httpClients)
            httpClient.Dispose();
        _root.Dispose();
    }

    public static TheoryData<WhiteListFlatFileArchiveKind> Kinds => [WhiteListFlatFileArchiveKind.Binary, WhiteListFlatFileArchiveKind.MinistryArchive];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string WorkDirectory => _root.File("work");

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task RefreshAsync_DiskStores_KeepsTheArchiveAndImportsTheDay(WhiteListFlatFileArchiveKind kind)
    {
        // Arrange
        using var hot = HotStore("hot");
        var cold = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = _root.File("cold") });

        // Act
        var result = await CreateSut(hot, cold, kind).RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.Message)));
        (await hot.GetDayAsync(Day, Token)).Value.ShouldBe(result.Value.Day);
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.Download);
        (await cold.ListDaysAsync(Token)).Value.ShouldHaveSingleItem().Date.ShouldBe(Day);
        StoredArchive.Recognize(await FirstBytesAsync(cold)).ShouldBe(kind);
        Directory.GetFiles(_root.File("hot")).Select(Path.GetFileName).ShouldBe(["20191121.bin"]);
        Directory.GetFiles(_root.File("cold")).Select(Path.GetFileName).ShouldBe(["20191121.archive"]);
        Directory.GetFiles(WorkDirectory).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task RestoreAsync_DiskStores_RestoresTheDayWithoutARequest(WhiteListFlatFileArchiveKind kind)
    {
        // Arrange: another process's hot store refreshed the day into the shared archive store.
        var cold = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = _root.File("cold") });
        using var first = HotStore("first");
        var refreshed = await CreateSut(first, cold, kind).RefreshAsync(Day, Token);
        using var hot = HotStore("hot");

        // Act
        var result = await CreateSut(hot, cold, kind).RestoreAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.Message)));
        result.Value.Day.ShouldBe(refreshed.Value.Day);
        result.Value.Source.ShouldBe(WhiteListFlatFileRefreshSource.Archive);
        (await hot.GetDayAsync(Day, Token)).Value.ShouldBe(result.Value.Day);
        _requests.ShouldBe(1);
        Directory.GetFiles(_root.File("cold")).Select(Path.GetFileName).ShouldBe(["20191121.archive"]);
        Directory.GetFiles(WorkDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task RestoreAsync_DayNotInTheDiskArchiveStore_ReturnsArchiveNotFoundErrorWithTheDay()
    {
        // Arrange
        var cold = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = _root.File("cold") });
        using var hot = HotStore("hot");

        // Act
        var result = await CreateSut(hot, cold, WhiteListFlatFileArchiveKind.Binary).RestoreAsync(Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileArchiveNotFoundError>().Date.ShouldBe(Day);
        _requests.ShouldBe(0);
    }

    [Fact]
    public async Task RefreshAsync_DamagedArchive_ReplacesItAndKeepsItAsThePreviousArchive()
    {
        // Arrange: a refresh kept the day's binary file, which then lost a byte of its first list.
        var cold = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = _root.File("cold") });
        using (var first = HotStore("first"))
            (await CreateSut(first, cold, WhiteListFlatFileArchiveKind.Binary).RefreshAsync(Day, Token)).IsSuccess.ShouldBeTrue();
        var path = Path.Join(_root.File("cold"), "20191121.archive");
        var damaged = await File.ReadAllBytesAsync(path, Token);
        damaged[FlatFile.Binary.BinaryDayFormat.HeaderLength] ^= 0xFF;
        await File.WriteAllBytesAsync(path, damaged, Token);
        using var hot = HotStore("hot");

        // Act
        var result = await CreateSut(hot, cold, WhiteListFlatFileArchiveKind.Binary).RefreshAsync(Day, Token);

        // Assert
        result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors.Select(e => e.Message)));
        _requests.ShouldBe(2);
        Directory.GetFiles(_root.File("cold")).Select(Path.GetFileName).ShouldBe(["20191121.archive", "20191121.previous"], ignoreOrder: true);
        (await File.ReadAllBytesAsync(Path.Join(_root.File("cold"), "20191121.previous"), Token)).ShouldBe(damaged);
        Directory.GetFiles(WorkDirectory).ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ArchiveWriteFails_ThrowsAndLeavesTheStoresAsTheyWere()
    {
        // Arrange: the archive store's file fails its writes, as on a full disk.
        using var hot = HotStore("hot");
        var cold = new WhiteListFlatFileDiskArchiveStore(new WhiteListFlatFileDiskArchiveStoreOptions { Directory = _root.File("cold") })
        {
            CreateFile = static path =>
            {
#pragma warning disable IDISP001 // FullDiskStream owns the file, and the store disposes FullDiskStream.
                var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous);
#pragma warning restore IDISP001
                return new FullDiskStream(file);
            },
        };

        // Act & Assert
        await Should.ThrowAsync<IOException>(async () => await CreateSut(hot, cold, WhiteListFlatFileArchiveKind.Binary).RefreshAsync(Day, Token));
        (await hot.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        (await cold.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        Directory.GetFiles(_root.File("cold")).ShouldBeEmpty();
        Directory.Exists(_root.File("hot")).ShouldBeFalse();
        Directory.GetFiles(WorkDirectory).ShouldBeEmpty();
    }

    private WhiteListFlatFileDiskStore HotStore(string name) => new(new WhiteListFlatFileDiskStoreOptions { Directory = _root.File(name) });

    private WhiteListFlatFileRefresher CreateSut(IWhiteListFlatFileStore hot, IWhiteListFlatFileArchiveStore cold, WhiteListFlatFileArchiveKind kind)
    {
        var handler = new DelegatingStubHttpMessageHandler((_, _) =>
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ArchiveFixtures.Bytes("valid.7z")) });
        });
        var httpClient = new HttpClient(handler);
        _httpClients.Add(httpClient);
        var client = new WhiteListFlatFileDownloadClient(httpClient, new WhiteListFlatFileOptions { WorkDirectory = WorkDirectory }, new FakeTimeProvider(Now));
        IWhiteListFlatFileArchiveFormat format = kind == WhiteListFlatFileArchiveKind.Binary
            ? new WhiteListFlatFileBinaryArchiveFormat()
            : new WhiteListFlatFileMinistryArchiveFormat();
        return new WhiteListFlatFileRefresher(client, hot, cold, format, timeProvider: new FakeTimeProvider(Now));
    }

    private static async Task<byte[]> FirstBytesAsync(WhiteListFlatFileDiskArchiveStore store)
    {
        using var stream = (await store.OpenAsync(Day, Token)).Value;
        var prefix = new byte[8];
        await stream.ReadExactlyAsync(prefix, Token);
        return prefix;
    }
}
