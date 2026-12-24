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

    [Fact]
    public async Task CheckNipBankAccountAsync_Cancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var sut = new WhiteListFlatFileVerifier(await MinistryStoreAsync("memory"));

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(() => sut.CheckNipBankAccountAsync(LeakNip, LeakAccount, Day, new CancellationToken(true)));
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
