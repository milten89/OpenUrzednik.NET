using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
#if NET
using OpenUrzednik.TestCommon;
#endif

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

// The day's info as the checks get it, on the built-in stores: no second task around the store's completed one (#631).
public sealed partial class WhiteListFlatFileVerifierTest
{
#if NET
    // A span that records and allocates nothing, where a substitute would allocate.
    private static readonly IOpenUrzednikSpan SilentSpan = NullOpenUrzednikTraceSource.Instance.StartSpan("check");

#endif
    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task GetDayAsync_BuiltInStoreAnswersAtOnce_ReturnsTheStoresOwnTask(string kind)
    {
        // Arrange
        var (store, sut) = await OpenedAsync(await MinistryStoreAsync(kind));
        var span = CheckSpan();

        // Act
        var info = sut.GetDayAsync("Check", ArchiveFixtures.Day, span, Token);

        // Assert
        info.ShouldBeSameAs(store.GetDayAsync(Day, Token));
        (await info).Value.ShouldBe(DayInfo);
        span.Received(1).SetTag("mf_white_list_flat_file.transformation_count", 5000);
    }

    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task GetDayAsync_BuiltInStoreAndTokenCancelled_ThrowsOperationCanceledException(string kind)
    {
        // Arrange
        var sut = CreateSut(await MinistryStoreAsync(kind));
        var span = CheckSpan();
        var cancelled = new CancellationToken(canceled: true);

        // Act
        var thrown = await Should.ThrowAsync<OperationCanceledException>(
            () => sut.GetDayAsync("Check", ArchiveFixtures.Day, span, cancelled));

        // Assert
        thrown.CancellationToken.ShouldBe(cancelled);
    }

    [Fact]
    public async Task GetDayAsync_DiskStoresFirstCheckOfADamagedFile_LogsAndRecordsTheError()
    {
        // Arrange: the store's check of the file ends later, and fails.
        var span = CheckSpan();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSutOnADamagedFile(DiskStore(), logger);

        // Act
        var info = await sut.GetDayAsync("Check", ArchiveFixtures.Day, span, Token);

        // Assert
        info.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
        ShouldHaveLoggedTheStoresFailure(logger);
        span.Received(1).SetTag("error.type", IntegrityCheckFailedError.ErrorCode);
        span.DidNotReceive().SetTag("mf_white_list_flat_file.transformation_count", Arg.Any<int>());
    }

#if NET
    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task GetDayAsync_BuiltInStore_AllocatesNothingOnTopOfTheStore(string kind)
    {
        // Arrange: the memory store's call allocates nothing (WhiteListFlatFileMemoryStoreTest), the disk store's only its check of the
        // file (DayDirectoryTest).
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var (store, sut) = await OpenedAsync(await MinistryStoreAsync(kind));
        var expected = ThreadAllocations.Measure(() => _ = store.GetDayAsync(Day, Token));

        // Act
        var allocated = ThreadAllocations.Measure(() => _ = sut.GetDayAsync("Check", ArchiveFixtures.Day, SilentSpan, Token));

        // Assert
        allocated.ShouldBe(expected, "the verifier returns the store's completed task (#631)");
    }
#endif

    // A recording span for a call below a check, which starts none itself.
    private IOpenUrzednikSpan CheckSpan()
    {
        var span = Substitute.For<IOpenUrzednikSpan>();
        _disposables.Add(span);
        span.IsRecording.Returns(true);
        return span;
    }

    // The store once it has opened the ministry's test day, so a built-in one answers at once, and a verifier on it.
    private static async Task<(IWhiteListFlatFileStore Store, WhiteListFlatFileVerifier Sut)> OpenedAsync(IWhiteListFlatFileStore store)
    {
        (await store.GetDayAsync(Day, Token)).IsSuccess.ShouldBeTrue();
        return (store, CreateSut(store));
    }

    // A verifier on the store, whose file of the ministry's test day is now shorter than a header.
    private static WhiteListFlatFileVerifier CreateSutOnADamagedFile(WhiteListFlatFileDiskStore store, IOpenUrzednikLogger logger)
    {
        File.WriteAllBytes(Path.Join(store.Days.Directory, "20191121.bin"), [1, 2, 3]);
        return CreateSut(store, logger);
    }

    private static void ShouldHaveLoggedTheStoresFailure(IOpenUrzednikLogger logger)
        => logger.Received(1).Log(OpenUrzednikLogLevel.Warning, Arg.Is<OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.StoreFailed),
            null, Arg.Any<string>(), "operation", "Check", "date", "2019-11-21", "code", IntegrityCheckFailedError.ErrorCode);
}
