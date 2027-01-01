using System.Text;

using NSubstitute;

#if NET
using OpenUrzednik.Core;
#endif
using OpenUrzednik.Core.Errors;
#if NET
using OpenUrzednik.Core.Telemetry;
#endif
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

public sealed partial class WhiteListFlatFileVerifierTest
{
    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task CheckNipAsync_NipInTheFile_ReturnsItsStatus(string kind)
    {
        // Arrange: a day whose exempt list holds the NIP alone (the ministry's test day holds no NIP alone).
        var day = FlatFileSamples.SampleDay.ToPublicDate();
        var nipHash = StoreDays.ReferenceChain("20261212" + "1120000411", 7);
        IWhiteListFlatFileStore store = kind == "disk" ? DiskStore() : new WhiteListFlatFileMemoryStore();
        using (var synthetic = await StoreDays.SyntheticAsync(_work, [FlatFileSamples.HashOf((0, 1))], [nipHash], rounds: 7))
            (await store.ImportAsync(synthetic, Token)).IsSuccess.ShouldBeTrue();
        var sut = new WhiteListFlatFileVerifier(store);

        // Act
        var found = await sut.CheckNipAsync("PL 112-000-04-11", day, Token);
        var missing = await sut.CheckNipAsync("9810000054", day, Token);

        // Assert
        found.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Exempt, false, day));
        missing.Value.ShouldBe(new WhiteListFlatFileCheckResult(null, false, day));
    }

    [Fact]
    public async Task CheckNipAsync_Hit_LooksUpTheNipsChainOnce()
    {
        // Arrange
        var store = SubstituteStore(matches: WhiteListFlatFileMatch.Active(0));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Active, false, Day));
        Lookups(store).ShouldHaveSingleItem().ShouldHaveSingleItem()
            .ShouldBe(HashChain.Compute(Encoding.ASCII.GetBytes("20191121" + "1810004094"), 5000));
    }

    [Fact]
    public async Task CheckNipAsync_InvalidNip_ReturnsAValidationErrorWithoutAskingTheStore()
    {
        // Arrange
        var store = SubstituteStore();
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipAsync("1234567890", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<ValidationError>();
        store.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task CheckNipAsync_DayNotInTheStore_ReturnsDayNotFound()
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(new WhiteListFlatFileMemoryStore());

        // Act
        var result = await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(Day);
    }

    [Fact]
    public async Task CheckNipAsync_StoreFailsALookup_ReturnsItsError()
    {
        // Arrange
        var error = new TestError("The store failed.");
        var store = SubstituteStore();
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(Core.OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(error));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
    }

    [Fact]
    public async Task CheckNipAsync_DayDeletedBeforeTheLookup_ReturnsDayNotFoundAndRecordsIt()
    {
        // Arrange: the store had the day's info, then lost the day before the lookup.
        var (logger, span, tracer) = TelemetrySubstitutes();
        var store = SubstituteStore();
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(Core.OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(new NotFoundError("Gone.")));
        var sut = CreateSut(store, logger, tracer);

        // Act
        var result = await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(Day);
        logger.Received(1).Log(Core.Telemetry.OpenUrzednikLogLevel.Warning,
            Arg.Is<Core.Telemetry.OpenUrzednikEventId>(id => id.Id == WhiteListFlatFileLogEvents.DayNotFound), null, Arg.Any<string>(),
            "date", "2019-11-21", "operation", nameof(WhiteListFlatFileVerifier.CheckNipAsync));
        span.Received(1).SetTag("error.type", NotFoundError.ErrorCode);
    }

    [Fact]
    public async Task CheckNipAsync_InfoWithInvalidRounds_ReturnsHeaderInvalid()
    {
        // Arrange
        var store = SubstituteStore(DayInfo with { TransformationCount = 0 });
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipAsync("1810004094", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("transformationCount");
        Lookups(store).ShouldBeEmpty();
    }

    [Fact]
    public void CheckNipAsync_NullNip_ThrowsSynchronously()
    {
        // Arrange
        var sut = CreateSut(SubstituteStore());

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = sut.CheckNipAsync(null!, Day, Token); }).ParamName.ShouldBe("nip");
    }

    [Theory]
    [InlineData("found")]
    [InlineData("invalid")]
    [InlineData("notFound")]
    public async Task CheckNipAsync_AnyOutcome_DoesNotLeakTheNip(string outcome)
    {
        // Arrange
        var telemetry = new RecordingTelemetry();
        IWhiteListFlatFileStore store = outcome == "notFound" ? new WhiteListFlatFileMemoryStore() : SubstituteStore(matches: WhiteListFlatFileMatch.Exempt(0));
        var sut = CreateSut(store, telemetry, telemetry);
        var nip = outcome == "invalid" ? "7368125417" : LeakNip;

        // Act
        var result = await sut.CheckNipAsync(nip, Day, Token);

        // Assert
        result.IsSuccess.ShouldBe(outcome == "found");
        result.ShouldNotLeak(telemetry, nip);
    }

#if NET
    [Theory]
    [MemberData(nameof(AtOnceStoreKinds))]
    public async Task CheckNipAsync_StoreAnswersAtOnce_AllocatesNothingForTheStoreCalls(string kind)
    {
        // Arrange: from the end of GetDayAsync, where the verifier tags the rounds, to the tag of FindAsync's match.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        using var span = new MarkingSpan(TransformationCountTag, ListTag);
        var sut = await AtOnceSutAsync(kind, await MinistryStoreAsync(kind), span);
        var expected = ThreadAllocations.Measure(() =>
        {
            _sink = new WhiteListFlatFileHash[1];
            NewFindStateMachine();
        });

        // Act
        var allocated = MeasurePart(span, () => sut.CheckNipAsync("1810004094", Day, Token));

        // Assert
        allocated.ShouldBe(expected, "only the array of the hash to look up, no task of a store call (#631)");
        (await sut.CheckNipAsync("1810004094", Day, Token)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("memoryWithoutTheDay")]
    [InlineData("appGetDayFails")]
    [InlineData("appFindFails")]
    public async Task CheckNipAsync_StoreFailsAtOnce_AllocatesNoTaskForTheFailure(string failure)
    {
        // Arrange: from the span's status, which the verifier sets in the method around the store call, to the check's end.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        using var span = new MarkingSpan(MarkingSpan.Status, MarkingSpan.Ended);
        var store = failure == "memoryWithoutTheDay"
            ? new WhiteListFlatFileMemoryStore()
            : FailingAppStore(failure == "appGetDayFails");
        var sut = CreateSut(store, traceSource: span, metrics: NullOpenUrzednikMetrics.Instance);
        IReadOnlyList<OpenUrzednikError> errors = [new TestError("The store failed.")];
        var success = false;
        var expected = ThreadAllocations.Measure(() =>
        {
            success |= OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(errors).IsSuccess;
            success |= OpenUrzednikResult.Failure<WhiteListFlatFileCheckResult>(errors).IsSuccess;
        });

        // Act
        var allocated = MeasurePart(span, () => sut.CheckNipAsync("1810004094", Day, Token));

        // Assert
        allocated.ShouldBe(expected, "only the errors of the verifier's and the check's failure, no task (#631)");
        success.ShouldBeFalse();
        (await sut.CheckNipAsync("1810004094", Day, Token)).IsFailure.ShouldBeTrue();
    }
#endif

    private WhiteListFlatFileDiskStore DiskStore()
    {
        var directory = new TempDirectory();
        _disposables.Add(directory);
        var store = new WhiteListFlatFileDiskStore(new WhiteListFlatFileDiskStoreOptions { Directory = directory.FullPath });
        _disposables.Add(store);
        return store;
    }
}
