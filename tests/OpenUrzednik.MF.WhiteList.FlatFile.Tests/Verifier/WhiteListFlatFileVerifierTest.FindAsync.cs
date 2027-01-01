using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;
#if NET
using OpenUrzednik.TestCommon;
#endif

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

// A lookup as the checks make it, on the built-in stores: no second task around the store's completed one (#631).
public sealed partial class WhiteListFlatFileVerifierTest
{
    // No hash of a day is 64 zero bytes: a lookup of it finds nothing.
    private static readonly WhiteListFlatFileHash[] MissingHash = [default];

    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task FindAsync_BuiltInStoreAnswersAtOnce_ReturnsTheStoresOwnTask(string kind)
    {
        // Arrange
        var (store, sut) = await OpenedAsync(await MinistryStoreAsync(kind));
        var span = CheckSpan();

        // Act
        var found = sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, span, Token);

        // Assert
        found.ShouldBeSameAs(store.FindAsync(Day, MissingHash, Token));
        (await found).Value.ShouldBe(WhiteListFlatFileMatch.None);
    }

    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task FindAsync_BuiltInStoreAndTokenCancelled_ThrowsOperationCanceledException(string kind)
    {
        // Arrange
        var sut = CreateSut(await MinistryStoreAsync(kind));
        var span = CheckSpan();
        var cancelled = new CancellationToken(canceled: true);

        // Act
        var thrown = await Should.ThrowAsync<OperationCanceledException>(
            () => sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, span, cancelled));

        // Assert
        thrown.CancellationToken.ShouldBe(cancelled);
    }

    [Fact]
    public async Task FindAsync_BuiltInStoreLostTheDay_LogsAndRecordsDayNotFound()
    {
        // Arrange: the store answers at once that it doesn't have the day.
        var span = CheckSpan();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSut(new WhiteListFlatFileMemoryStore(), logger);

        // Act
        var found = await sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, span, Token);

        // Assert
        found.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(Day);
        logger.Received(1).Log(OpenUrzednikLogLevel.Warning, Arg.Is<OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.DayNotFound),
            null, Arg.Any<string>(), "date", "2019-11-21", "operation", "Check");
        span.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
    }

    [Fact]
    public async Task FindAsync_DiskStoresFirstCheckOfADamagedFile_LogsAndRecordsTheError()
    {
        // Arrange: the store's check of the file ends later, and fails.
        var span = CheckSpan();
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var sut = CreateSutOnADamagedFile(DiskStore(), logger);

        // Act
        var found = await sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, span, Token);

        // Assert
        found.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>();
        ShouldHaveLoggedTheStoresFailure(logger);
        span.Received(1).SetTag("error.type", IntegrityCheckFailedError.ErrorCode);
    }

#if NET
    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task FindAsync_BuiltInStoresUsualAnswer_AllocatesNothing(string kind)
    {
        // Arrange: the store's own completed task for the answer (#547) is warmed up first.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        var (store, sut) = await OpenedAsync(await MinistryStoreAsync(kind));
        (await store.FindAsync(Day, MissingHash, Token)).Value.ShouldBe(WhiteListFlatFileMatch.None);

        // Act
        var allocated = ThreadAllocations.Measure(() => _ = sut.FindAsync("Check", ArchiveFixtures.Day, MissingHash, SilentSpan, Token));

        // Assert
        allocated.ShouldBe(0, "the verifier returns the store's completed task (#631)");
    }
#endif
}
