using System.Text;

using NSubstitute;

using OpenUrzednik.Core;
using OpenUrzednik.Core.Errors;
using OpenUrzednik.MF.WhiteList.FlatFile.Checks;
using OpenUrzednik.TestCommon;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Verifier;

public sealed partial class WhiteListFlatFileVerifierTest
{
    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task CheckNipBankAccountAsync_MinistryTestPairs_ReturnTheirStatus(string kind)
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(await MinistryStoreAsync(kind));
        var pairs = MinistryTestPairs.All;

        // Act
        var results = new List<WhiteListFlatFileCheckResult>();
        foreach (var pair in pairs)
            results.Add((await sut.CheckNipBankAccountAsync(pair.Nip, pair.Account, Day, Token)).Value);

        // Assert: all 17, the three virtual accounts at bank 10205561 through the mask although their NRB check digits are invalid.
        pairs.Length.ShouldBe(17);
        results.ShouldBe(pairs.Select(pair => new WhiteListFlatFileCheckResult(pair.Status, pair.VirtualAccount, Day)).ToList());
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_AppStoreReturnsWithAnAsyncLocalChanged_KeepsItOutOfItsNextCall()
    {
        // Arrange: a store whose methods aren't async and leave an AsyncLocal changed when they return, as one that starts an activity
        // for its task to end leaves Activity.Current.
        var ambient = new AsyncLocal<string?>();
        var seen = new List<string?>();
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(_ => Answer(DayInfo));
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Answer(WhiteListFlatFileMatch.None));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert: the day's info, the exact hash, then the mask's candidate.
        result.Value.VatStatus.ShouldBeNull();
        seen.ShouldBe([null, null, null]);

        Core.OpenUrzednikResult<T> Answer<T>(T value)
        {
            seen.Add(ambient.Value);
            ambient.Value = "the store's";
            return Core.OpenUrzednikResult.Success(value);
        }
    }

    [Theory]
    [MemberData(nameof(MinistryTestPairs.Virtual), MemberType = typeof(MinistryTestPairs))]
    public async Task CheckNipBankAccountAsync_AccountWithInvalidCheckDigits_IsLookedUp(string nip, string account)
    {
        // Arrange: the ministry's three virtual accounts have invalid NRB check digits; only the format is checked.
        var store = SubstituteStore();
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync(nip, account, Day, Token);

        // Assert
        result.Value.VatStatus.ShouldBeNull();
        Lookups(store).ShouldNotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task CheckNipBankAccountAsync_VirtualAccountInTheFile_ReturnsItsStatusThroughTheMask(string kind)
    {
        // Arrange: a day whose active list holds the mask candidate of a valid account, as the ministry's day holds those of its test pairs.
        var day = FlatFileSamples.SampleDay.ToPublicDate();
        var candidate = StoreDays.ReferenceChain(string.Concat("20261212" + LeakNip + "XX10901014", LeakAccount.AsSpan(10)), 7);
        IWhiteListFlatFileStore store = kind == "disk" ? DiskStore() : new WhiteListFlatFileMemoryStore();
        using (var synthetic = await StoreDays.SyntheticAsync(_work, [candidate], [], rounds: 7, masks: ["XX10205561YYYYXXXXXXXXXXXX", "XX10901014YYYYYYYYYYYYYYYY"]))
            (await store.ImportAsync(synthetic, Token)).IsSuccess.ShouldBeTrue();
        var sut = new WhiteListFlatFileVerifier(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Active, true, day));
    }

    [Theory]
    [MemberData(nameof(StoreKinds))]
    public async Task CheckNipBankAccountAsync_PairNotInTheFile_ReturnsNoStatus(string kind)
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(await MinistryStoreAsync(kind));

        // Act
        var result = await sut.CheckNipBankAccountAsync("PL 981-000-00-54", "PL61 1090 1014 0000 0712 1981 2874", new DateTime(2019, 11, 21, 18, 0, 0), Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(null, false, Day));
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_FormattedIdentifiers_AreNormalized()
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(await MinistryStoreAsync("memory"));

        // Act
        var result = await sut.CheckNipBankAccountAsync("PL981-000-00-54", "PL 70 1020 3570 9724 5467 2980 3218", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Active, false, Day));
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_ExactHit_LooksUpOnce()
    {
        // Arrange
        var store = SubstituteStore(matches: WhiteListFlatFileMatch.Exempt(0));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Exempt, false, Day));
        var lookup = Lookups(store).ShouldHaveSingleItem().ShouldHaveSingleItem();
        lookup.ShouldBe(HashChain.Compute(Encoding.ASCII.GetBytes("20191121" + "1810004094" + "38102055610000320209756141"), 5000));
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_MissAtABankWithMasks_LooksUpTheCandidatesInMaskOrder()
    {
        // Arrange
        string[] masks = ["XX10205561YYYYXXXXXXXXXXXX", "XX10101423YYYYYYYYYYYYYYYY", "XX10205561YYYYYYYYYYYYYYYY"];
        var store = SubstituteStore(DayInfo with { TransformationCount = 3, Masks = masks }, WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.Active(1));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Active, true, Day));
        var lookups = Lookups(store);
        lookups.Count.ShouldBe(2);
        lookups[1].ShouldBe([Chain("XX102055610000XXXXXXXXXXXX", 3), Chain("XX102055610000320209756141", 3)]);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_NoCandidateMatches_ReturnsNoStatus()
    {
        // Arrange
        var store = SubstituteStore(matches: [WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.None]);
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(null, false, Day));
        Lookups(store).Count.ShouldBe(2);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_MissAtABankWithoutMasks_LooksUpOnce()
    {
        // Arrange
        var store = SubstituteStore();
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("9810000054", "70102035709724546729803218", Day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(null, false, Day));
        Lookups(store).Count.ShouldBe(1);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_InvalidNipAndAccount_ReturnsBothErrorsWithoutAskingTheStore()
    {
        // Arrange
        var store = SubstituteStore();
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1234567890", "12345", Day, Token);

        // Assert
        result.Errors.Count.ShouldBe(2);
        result.Errors.ShouldAllBe(error => error is ValidationError);
        store.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_DayNotInTheStore_ReturnsDayNotFound()
    {
        // Arrange
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(new NotFoundError("A store's own error.")));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", new DateTime(2019, 11, 21, 9, 0, 0, DateTimeKind.Utc), Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDayNotFoundError>().Date.ShouldBe(Day);
        await store.Received(1).GetDayAsync(Day, Token);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_StoreFailsToGetTheDay_ReturnsItsError()
    {
        // Arrange
        var error = new TestError("The store failed.");
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(OpenUrzednikResult.Failure<WhiteListFlatFileDayInfo>(error));
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CheckNipBankAccountAsync_StoreFailsALookup_ReturnsItsError(int failingLookup)
    {
        // Arrange
        var error = new TestError("The store failed.");
        var store = SubstituteStore();
        var failure = OpenUrzednikResult.Failure<WhiteListFlatFileMatch>(error);
        var none = OpenUrzednikResult.Success(WhiteListFlatFileMatch.None);
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>())
            .Returns(failingLookup == 0 ? failure : none, failure);
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeSameAs(error);
        Lookups(store).Count.ShouldBe(failingLookup + 1);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_InfoOfAnotherDay_ReturnsDateMismatchWithoutALookup()
    {
        // Arrange
        var store = SubstituteStore(DayInfo with { Date = Day.AddDays(-1) });
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileDateMismatchError>();
        Lookups(store).ShouldBeEmpty();
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_InfoWithAnInvalidMask_ReturnsHeaderInvalid()
    {
        // Arrange
        var store = SubstituteStore(DayInfo with { Masks = ["XX10205561YYYYXXXXXXXXXXX"] });
        var sut = CreateSut(store);

        // Act
        var result = await sut.CheckNipBankAccountAsync("1810004094", "38102055610000320209756141", Day, Token);

        // Assert
        result.Errors.ShouldHaveSingleItem().ShouldBeOfType<WhiteListFlatFileHeaderInvalidError>().Field.ShouldBe("masks");
    }

    [Fact]
    public void CheckNipBankAccountAsync_NullArguments_ThrowSynchronously()
    {
        // Arrange
        var sut = CreateSut(SubstituteStore());

        // Act & Assert
        Should.Throw<ArgumentNullException>(() => { _ = sut.CheckNipBankAccountAsync(null!, LeakAccount, Day, Token); }).ParamName.ShouldBe("nip");
        Should.Throw<ArgumentNullException>(() => { _ = sut.CheckNipBankAccountAsync(LeakNip, null!, Day, Token); }).ParamName.ShouldBe("bankAccount");
    }

#if NET
    [Theory]
    [MemberData(nameof(AtOnceStoreKinds))]
    public async Task CheckNipBankAccountAsync_VirtualAccountAndStoreAnswersAtOnce_AllocatesNothingForTheStoreCalls(string kind)
    {
        // Arrange: the part CheckNipAsync_StoreAnswersAtOnce_AllocatesNothingForTheStoreCalls measures, with two lookups: the account's own hash, then the mask's candidate.
        Assert.SkipWhen(ThreadAllocations.UnderStryker, ThreadAllocations.SkippedUnderStryker);
        using var span = new MarkingSpan(TransformationCountTag, ListTag);
        var sut = await AtOnceSutAsync(kind, await MinistryStoreAsync(kind), span);
        var (nip, account, _, _) = MinistryTestPairs.All.First(pair => pair.VirtualAccount);
        var expected = ThreadAllocations.Measure(() =>
        {
            var prefix = new byte[ChainInput.NipMessageLength];
            _sink = prefix;
            _sink = new WhiteListFlatFileHash[1];
            NewFindStateMachine();
            _sink = MaskCandidates.Messages(DayInfo.Masks, account, prefix, out var count);
            _sink = new WhiteListFlatFileHash[count];
            NewFindStateMachine();
        });

        // Act
        var allocated = MeasurePart(span, () => sut.CheckNipBankAccountAsync(nip, account, Day, Token));

        // Assert
        allocated.ShouldBe(expected, "only the hashes to look up and their messages, no task of a store call (#631)");
        (await sut.CheckNipBankAccountAsync(nip, account, Day, Token)).Value.VirtualAccount.ShouldBeTrue();
    }
#endif

    [Fact]
    public async Task CheckNipBankAccountAsync_Cancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(await MinistryStoreAsync("memory"));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, new CancellationToken(true)));
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Balanced, null)]
    [InlineData(WhiteListFlatFileProfile.Memory, null)]
    [InlineData(WhiteListFlatFileProfile.Speed, null)]
    [InlineData(WhiteListFlatFileProfile.Speed, 2)]
    [InlineData(WhiteListFlatFileProfile.Balanced, 8)]
    public async Task CheckNipBankAccountAsync_VirtualAccountAmongManyMasks_ReturnsItsStatusWithEveryProfile(WhiteListFlatFileProfile profile, int? parallelism)
    {
        // Arrange: the active list holds the candidate of the 17th of 23 masks of the account's bank; one thread or several (#479).
        var day = FlatFileSamples.SampleDay.ToPublicDate();
        var masks = BankMasks();
        var candidate = StoreDays.ReferenceChain("20261212" + LeakNip + Candidate(masks[16]), 7);
        var store = new WhiteListFlatFileMemoryStore();
        using (var synthetic = await StoreDays.SyntheticAsync(_work, [candidate], [], rounds: 7, masks: masks))
            (await store.ImportAsync(synthetic, Token)).IsSuccess.ShouldBeTrue();
        var sut = new WhiteListFlatFileVerifier(store, new WhiteListFlatFileOptions { Profile = profile, MaxMaskCandidateThreads = parallelism });

        // Act
        var result = await sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, day, Token);

        // Assert
        result.Value.ShouldBe(new WhiteListFlatFileCheckResult(VatStatus.Active, true, day));
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_SeveralThreads_LooksUpTheCandidatesOneThreadComputes()
    {
        // Arrange: the same miss at a bank with 23 masks, on one thread (Balanced) and over eight (Speed's override).
        var info = new WhiteListFlatFileDayInfo(Day, 7, BankMasks(), 15, 2);
        var serialStore = SubstituteStore(info);
        var parallelStore = SubstituteStore(info);
        var serial = new WhiteListFlatFileVerifier(serialStore);
        var parallel = new WhiteListFlatFileVerifier(parallelStore, new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Speed, MaxMaskCandidateThreads = 8 });

        // Act
        await serial.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, Token);
        await parallel.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, Token);

        // Assert: the exact hash, then the 23 candidates in the masks' order, the same on both.
        var expected = Lookups(serialStore);
        expected.Select(hashes => hashes.Count).ShouldBe([1, 23]);
        Lookups(parallelStore).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WhiteListFlatFileProfile.Speed, null)]
    [InlineData(WhiteListFlatFileProfile.Balanced, 2)]
    public async Task CheckNipBankAccountAsync_CancelledBeforeTheCandidatesOnSeveralThreads_ThrowsOperationCanceledException(WhiteListFlatFileProfile profile,
        int? parallelism)
    {
        // Arrange: the caller cancels while the store looks up the exact hash; Speed's threads then don't start the candidates' chains.
        // Speed takes every logical processor: at least two runs of the 23 candidates on a machine with two or more.
        Assert.SkipWhen(parallelism is null && Environment.ProcessorCount < 2, "One logical processor: Speed computes the candidates on the calling thread.");
        using var cancellation = new CancellationTokenSource();
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Success(new WhiteListFlatFileDayInfo(Day, 7, BankMasks(), 15, 2)));
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            await cancellation.CancelAsync();
            return OpenUrzednikResult.Success(WhiteListFlatFileMatch.None);
        });
        var sut = new WhiteListFlatFileVerifier(store, new WhiteListFlatFileOptions { Profile = profile, MaxMaskCandidateThreads = parallelism });

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() => sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, cancellation.Token));

        // Assert: the candidates are never looked up.
        Lookups(store).Count.ShouldBe(1);
    }

    [Fact]
    public async Task CheckNipBankAccountAsync_CancelledBeforeTheCandidatesOnOneThread_LeavesTheCancellationToTheStore()
    {
        // Arrange: one thread has no point to stop at between the chains, as before the profiles; the store gets the cancelled token
        // with the candidates (a built-in store then throws).
        using var cancellation = new CancellationTokenSource();
        var store = Substitute.For<IWhiteListFlatFileStore>();
        store.GetDayAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(OpenUrzednikResult.Success(new WhiteListFlatFileDayInfo(Day, 7, BankMasks(), 15, 2)));
        store.FindAsync(Arg.Any<DateTime>(), Arg.Any<IReadOnlyList<WhiteListFlatFileHash>>(), Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            await cancellation.CancelAsync();
            return OpenUrzednikResult.Success(WhiteListFlatFileMatch.None);
        });
        var sut = new WhiteListFlatFileVerifier(store, new WhiteListFlatFileOptions { Profile = WhiteListFlatFileProfile.Balanced });

        // Act
        var result = await sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, cancellation.Token);

        // Assert
        result.Value.VatStatus.ShouldBeNull();
        Lookups(store).Select(hashes => hashes.Count).ShouldBe([1, 23]);
        store.ReceivedCalls().Last().GetArguments()[2].ShouldBe(cancellation.Token);
    }

    [Theory]
    [InlineData("found")]
    [InlineData("virtual")]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("notFound")]
    public async Task CheckNipBankAccountAsync_AnyOutcome_DoesNotLeakTheIdentifiers(string outcome)
    {
        // Arrange
        var telemetry = new RecordingTelemetry();
        var store = outcome switch
        {
            "found" => SubstituteStore(matches: WhiteListFlatFileMatch.Active(0)),
            "virtual" => SubstituteStore(DayInfo with { Masks = ["XX10901014YYYYYYYYYYYYYYYY"] }, WhiteListFlatFileMatch.None, WhiteListFlatFileMatch.Exempt(0)),
            "notFound" => new WhiteListFlatFileMemoryStore(),
            _ => SubstituteStore(),
        };
        var sut = CreateSut(store, telemetry, telemetry);
        var account = outcome == "invalid" ? string.Concat(LeakAccount.AsSpan(0, 25), "X") : LeakAccount;

        // Act
        var result = await sut.CheckNipBankAccountAsync(LeakNip, account, Day, Token);

        // Assert
        (result.IsSuccess ? outcome != "invalid" && outcome != "notFound" : outcome is "invalid" or "notFound").ShouldBeTrue();
        result.ShouldNotLeak(telemetry, LeakNip, account);
    }

    private static WhiteListFlatFileHash Chain(string account, int rounds)
        => HashChain.Compute(Encoding.ASCII.GetBytes("20191121" + "1810004094" + account), rounds);
}
