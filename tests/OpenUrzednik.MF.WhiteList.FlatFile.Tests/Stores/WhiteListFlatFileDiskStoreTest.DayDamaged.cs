using NSubstitute;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Telemetry;

using Shouldly;

namespace OpenUrzednik.MF.WhiteList.FlatFile.Tests.Stores;

// The store's report of a damaged day it keeps (#554): once per damage, as its log entry, on the lookup that found it.
public sealed partial class WhiteListFlatFileDiskStoreTest
{
    private static readonly WhiteListFlatFileDamagedDay[] DaysTakenOut = [WhiteListFlatFileDamagedDay.Remove, WhiteListFlatFileDamagedDay.Quarantine];

    public static MatrixTheoryData<WhiteListFlatFileDamagedDay, string> DamageTheStoreTakesOut()
        => new(DaysTakenOut, [DamageKind.Opening, DamageKind.Block, DamageKind.Index]);

    // Where a lookup finds the damage: the first mapping's check, a block the lookup reads, or a prefix index entry that doesn't fit its
    // list.
    private static class DamageKind
    {
        internal const string Opening = "opening";
        internal const string Block = "block";
        internal const string Index = "index";
    }

    [Theory]
    [InlineData(DamageKind.Opening)]
    [InlineData(DamageKind.Block)]
    [InlineData(DamageKind.Index)]
    public async Task DayDamaged_DamageFoundTwice_IsRaisedOnceWithTheLookupsError(string kind)
    {
        // Arrange
        var (store, day, damaged) = await DamagedAsync(kind);
        var reports = new List<(object? Sender, WhiteListFlatFileDayDamagedEventArgs Args)>();
        store.DayDamaged += (sender, args) => reports.Add((sender, args));

        // Act
        var result = await store.FindAsync(day, [damaged], Token);
        await store.FindAsync(day, [damaged], Token);

        // Assert
        var (from, report) = reports.ShouldHaveSingleItem();
        from.ShouldBeSameAs(store);
        report.Day.ShouldBe(day);
        report.Day.Kind.ShouldBe(DateTimeKind.Unspecified);
        var error = result.Errors.ShouldHaveSingleItem();
        report.Error.GetType().ShouldBe(error.GetType());
        report.Error.Message.ShouldBe(error.Message);
        (report.Error as WhiteListFlatFileBlockDamagedError)?.Offset.ShouldBe(((WhiteListFlatFileBlockDamagedError)error).Offset);
    }

    [Fact]
    public async Task DayDamaged_TwoDamagedBlocks_IsRaisedForEach()
    {
        // Arrange: blocks 1 and 4 of a day imported with damaged blocks (#553).
        var (day, active, exempt) = await BlockDays.DamagedDayAsync(Work, 1, 4);
        using var dayScope = day;
        var (store, _) = await DiskStoreWithAsync(day);
        var offsets = new List<long>();
        store.DayDamaged += (_, args) => offsets.Add(((WhiteListFlatFileBlockDamagedError)args.Error).Offset);

        // Act
        await store.FindAsync(SyntheticDay, [active[64]], Token);
        await store.FindAsync(SyntheticDay, [exempt[99]], Token);

        // Assert
        offsets.ShouldBe([BlockDays.BlockOffset(1), BlockDays.BlockOffset(4)]);
    }

    [Fact]
    public async Task DayDamaged_Raised_ComesAfterTheLogEntry()
    {
        // Arrange
        var logger = Substitute.For<IOpenUrzednikLogger>();
        var (store, _, active) = await DamagedBlockStoreAsync(WhiteListFlatFileDamagedDay.Keep, logger);
        var logged = -1;
        store.DayDamaged += (_, _) => logged = logger.ReceivedCalls().Count();

        // Act
        await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token);

        // Assert
        logged.ShouldBe(1);
    }

    [Theory]
    [MemberData(nameof(DamageTheStoreTakesOut))]
    public async Task DayDamaged_DayRemovedOrQuarantined_IsNeverRaised(WhiteListFlatFileDamagedDay damagedDay, string kind)
    {
        // Arrange
        var (store, day, damaged) = await DamagedAsync(kind, damagedDay);
        var reports = 0;
        store.DayDamaged += (_, _) => reports++;

        // Act
        var result = await store.FindAsync(day, [damaged], Token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        (await store.ListDaysAsync(Token)).Value.ShouldBeEmpty();
        reports.ShouldBe(0);
    }

    [Theory]
    [InlineData(DamageKind.Opening)]
    [InlineData(DamageKind.Block)]
    [InlineData(DamageKind.Index)]
    public async Task DayDamaged_HandlerThrows_FailsThatLookupOnly(string kind)
    {
        // Arrange
        var (store, day, damaged) = await DamagedAsync(kind);
        var exception = new InvalidOperationException("The handler failed.");
        var reports = 0;
        store.DayDamaged += (_, _) =>
        {
            reports++;
            throw exception;
        };

        // Act
        var thrown = await Should.ThrowAsync<InvalidOperationException>(async () => await store.FindAsync(day, [damaged], Token));
        var next = await store.FindAsync(day, [damaged], Token);

        // Assert: the damage was recorded before the report, so the next lookup returns its error and reports nothing.
        thrown.ShouldBeSameAs(exception);
        next.Errors.ShouldHaveSingleItem().ShouldBeAssignableTo<IntegrityCheckFailedError>();
        reports.ShouldBe(1);
    }

    [Fact]
    public async Task DayDamaged_DamagedBlock_IsRaisedOnTheLookupsThread()
    {
        // Arrange: the day is open, so the lookup reads the damaged block on its caller's thread.
        var (store, _, active) = await DamagedBlockStoreAsync(WhiteListFlatFileDamagedDay.Keep, NullOpenUrzednikLogger.Instance);
        (await store.FindAsync(SyntheticDay, [StoreDays.Hash(active[150])], Token)).IsSuccess.ShouldBeTrue();
        var thread = 0;
        store.DayDamaged += (_, _) => thread = Environment.CurrentManagedThreadId;

        // Act
        var caller = Environment.CurrentManagedThreadId;
        var find = store.FindAsync(SyntheticDay, [StoreDays.Hash(active[10])], Token);

        // Assert
        thread.ShouldBe(caller);
        (await find).IsFailure.ShouldBeTrue();
    }

    // A store with a damaged day, the day, and a hash whose lookup finds the damage. A block and an index are found by a lookup of an
    // open day: the day is opened first.
    private async Task<(WhiteListFlatFileDiskStore Store, DateTime Day, WhiteListFlatFileHash Damaged)> DamagedAsync(string kind,
        WhiteListFlatFileDamagedDay damagedDay = WhiteListFlatFileDamagedDay.Keep)
    {
        if (string.Equals(kind, DamageKind.Opening, StringComparison.Ordinal))
        {
            var (active, _) = await MinistryHashesAsync();
            var unopened = await DamagedStoreAsync(damagedDay);
            return (unopened.Store, MinistryDay, active[0]);
        }

        if (string.Equals(kind, DamageKind.Block, StringComparison.Ordinal))
        {
            var block = await DamagedBlockStoreAsync(damagedDay, NullOpenUrzednikLogger.Instance);
            (await block.Store.GetDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBeTrue();
            return (block.Store, SyntheticDay, StoreDays.Hash(block.Active[10]));
        }

        var index = await DamagedIndexStoreAsync(damagedDay, WhiteListFlatFileList.Active, NullOpenUrzednikLogger.Instance,
            WhiteListFlatFileReadMethod.MemoryMapped);
        (await index.Store.GetDayAsync(SyntheticDay, Token)).IsSuccess.ShouldBeTrue();
        return (index.Store, SyntheticDay, index.Damaged);
    }
}
